using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>With email set up, a new address of an account must be confirmed with a link sent to it before it replaces the old one (UI-09).</summary>
[Requirement("UI-09")]
public sealed class EmailChangeTests : IAsyncLifetime
{
    private const string NewEmail = "new+address@example.com";
    private const string ConfirmPath = "/app/api/email-change/confirm";

    private readonly AgFieldHubFactory _factory = new();
    private readonly FakeSmtpServer _smtp = new();
    private WebClient _client = null!;
    private TestUser _user = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _user = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(_user.Id, true, Cancellation);
        }

        _client = await _factory.CreateLoggedInClientAsync(_user);
        // The first visit of the admin area stores the server address.
        await _client.GetJsonAsync<object>("/app/api/admin/settings");
        using var response = await _client.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = _smtp.Port,
            security = "None",
            senderAddress = "hub@example.com",
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task The_address_changes_only_with_the_link_and_the_password_and_the_link_works_once()
    {
        var result = await AskAsync(NewEmail);

        Assert.True(result.ConfirmationSent);
        Assert.Equal(_user.Email, result.Account.Email);
        Assert.Equal(_user.Email, (await _client.OpenAsync()).Account!.Email);
        var link = LinkOf(await MailToAsync(NewEmail));

        // On another device, without a login.
        using var browser = _factory.CreateWebClient();
        await browser.OpenAsync();
        using (var wrong = await browser.PostAsync(ConfirmPath, link with { Password = "the password of a stranger" }))
        {
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "WrongPassword");
        }

        Assert.Equal(_user.Email, (await _client.OpenAsync()).Account!.Email);
        using (var confirmed = await browser.PostAsync(ConfirmPath, link))
        {
            Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        }

        Assert.Equal(NewEmail, (await browser.OpenAsync()).Account!.Email);
        using (var login = await _factory.CreateWebClient().LoginAsync(NewEmail, AgFieldHubFactory.Password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using (var old = await _factory.CreateWebClient().LoginAsync(_user.Email, AgFieldHubFactory.Password))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        }

        using var again = await browser.PostAsync(ConfirmPath, link);
        await AssertProblemAsync(again, HttpStatusCode.BadRequest, "InvalidLink");
    }

    /// <summary>After a typing mistake the user asks again; the link that went to a stranger must not work any more.</summary>
    [Fact]
    public async Task A_new_request_ends_the_earlier_link()
    {
        await AskAsync("mistyped@example.com");
        var mistyped = LinkOf(await MailToAsync("mistyped@example.com"));
        await AskAsync(NewEmail);
        var right = LinkOf(await MailToAsync(NewEmail));

        using (var response = await _client.PostAsync(ConfirmPath, mistyped))
        {
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InvalidLink");
        }

        using var confirmed = await _client.PostAsync(ConfirmPath, right);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
    }

    [Theory]
    [InlineData("other address")]
    [InlineData("other account")]
    [InlineData("tampered")]
    [InlineData("not base64")]
    [InlineData("expired")]
    [InlineData("password changed")]
    [InlineData("disabled")]
    [InlineData("to be deleted")]
    public async Task A_link_that_does_not_fit_changes_nothing(string broken)
    {
        await AskAsync(NewEmail);
        var link = LinkOf(await MailToAsync(NewEmail));
        switch (broken)
        {
            case "other address":
                link = link with { Email = "attacker@example.com" };
                break;
            case "other account":
                link = link with { UserId = (await _factory.AddUserAsync()).Id };
                break;
            case "tampered":
                link = link with { Token = link.Token[..^4] + "AAAA" };
                break;
            case "not base64":
                link = link with { Token = "!!" };
                break;
            case "expired":
                // ASP.NET Core Identity measures the age of its tokens with the real clock.
                var options = _factory.Services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value;
                Assert.Equal(IAccountStore.PasswordResetLifetime, options.TokenLifespan);
                options.TokenLifespan = TimeSpan.Zero;
                break;
            case "password changed":
                const string changed = "a new and uncommon password";
                (await _client.PutAsync("/app/api/account/password", new { currentPassword = AgFieldHubFactory.Password, newPassword = changed })).Dispose();
                link = link with { Password = changed };
                break;
            case "to be deleted":
                await using (var deletion = _factory.Services.CreateAsyncScope())
                {
                    // The last admin cannot be deleted.
                    await deletion.ServiceProvider.GetRequiredService<AccountAdministration>()
                        .SetAdminAsync((await _factory.AddUserAsync()).Id, true, Cancellation);
                    Assert.Equal(
                        RoleChangeResult.Changed,
                        await deletion.ServiceProvider.GetRequiredService<IAccountStore>()
                            .SetDeletionAsync(_user.Id, _factory.Clock.GetUtcNow().AddDays(7), Cancellation));
                }

                break;
            default:
                await using (var scope = _factory.Services.CreateAsyncScope())
                {
                    var administration = scope.ServiceProvider.GetRequiredService<AccountAdministration>();
                    await administration.SetAdminAsync((await _factory.AddUserAsync()).Id, true, Cancellation);
                    await administration.DisableAsync(_user.Id, Cancellation);
                }

                break;
        }

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using var response = await visitor.PostAsync(ConfirmPath, link);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InvalidLink");
        await using var check = _factory.Services.CreateAsyncScope();
        Assert.Equal(_user.Email, (await check.ServiceProvider.GetRequiredService<IAccountStore>().FindAsync(_user.Id, Cancellation))!.Email);
    }

    [Fact]
    public async Task An_address_taken_meanwhile_is_refused()
    {
        await AskAsync(NewEmail);
        var link = LinkOf(await MailToAsync(NewEmail));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountStore>()
                .CreateAsync(NewEmail, AgFieldHubFactory.Password, "Ann Newcomer", isAdmin: false, Cancellation);
        }

        using var response = await _client.PostAsync(ConfirmPath, link);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "EmailTaken");
        Assert.Equal(_user.Email, (await _client.OpenAsync()).Account!.Email);
    }

    [Theory]
    [InlineData("wrong password", "WrongPassword")]
    [InlineData("invalid address", "InvalidEmail")]
    [InlineData("taken address", "EmailTaken")]
    public async Task A_refused_change_sends_no_mail(string kind, string code)
    {
        var taken = await _factory.AddUserAsync();
        var (email, currentPassword) = kind switch
        {
            "wrong password" => (NewEmail, "not the password at all"),
            "invalid address" => ("not an address", AgFieldHubFactory.Password),
            _ => (taken.Email.ToUpperInvariant(), AgFieldHubFactory.Password),
        };

        using (var response = await _client.PutAsync("/app/api/account/email", new { email, currentPassword }))
        {
            await AssertProblemAsync(response, code == "EmailTaken" ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest, code);
        }

        // Mails go out in order: once this one is there, an earlier one would be too.
        await AskAsync("last@example.com");
        await MailToAsync("last@example.com");
        Assert.Single(_smtp.Mails);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Many_mails_and_wrong_passwords_at_the_link_are_slowed_down()
    {
        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            await AskAsync($"someone{i}@example.com");
        }

        using (var slowed = await _client.PutAsync("/app/api/account/email", new { email = NewEmail, currentPassword = AgFieldHubFactory.Password }))
        {
            await AssertProblemAsync(slowed, HttpStatusCode.TooManyRequests, "TooManyAttempts");
        }

        var link = LinkOf(await MailToAsync($"someone{FailureThrottle.FreeFailures}@example.com"));
        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            using var wrong = await _client.PostAsync(ConfirmPath, link with { Password = $"guess number {i} of a password" });
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "WrongPassword");
        }

        using var refused = await _client.PostAsync(ConfirmPath, link);
        await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "TooManyAttempts");
    }

    /// <summary>
    /// A refused request must not clear the count: a few mails, a refused request, a few mails and so on would send any
    /// number, and refused requests alone would find out which addresses have an account.
    /// </summary>
    [Theory]
    [InlineData("wrong password", true)]
    [InlineData("invalid address", true)]
    [InlineData("taken address", true)]
    [InlineData("taken address", false)]
    [Requirement("NFR-10")]
    public async Task Refused_changes_count_too(string kind, bool withEmail)
    {
        if (!withEmail)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var settings = scope.ServiceProvider.GetRequiredService<ISettingsStore>();
            var current = await settings.GetAsync(Cancellation);
            current.SmtpHost = null;
            await settings.SaveAsync(current, Cancellation);
            Assert.False((await settings.GetAsync(Cancellation)).EmailConfigured);
        }

        var taken = await _factory.AddUserAsync();
        for (var i = 0; i < FailureThrottle.FreeFailures; i++)
        {
            await AskAsync(withEmail ? $"someone{i}@example.com" : $"mine{i}@example.com");
        }

        var refused = new
        {
            email = kind switch { "taken address" => taken.Email, "invalid address" => "not an address", _ => NewEmail },
            currentPassword = kind == "wrong password" ? "not the password at all" : AgFieldHubFactory.Password,
        };
        using (var response = await _client.PutAsync("/app/api/account/email", refused))
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
            Assert.False(response.IsSuccessStatusCode);
        }

        using var slowed = await _client.PutAsync("/app/api/account/email", new { email = NewEmail, currentPassword = AgFieldHubFactory.Password });
        await AssertProblemAsync(slowed, HttpStatusCode.TooManyRequests, "TooManyAttempts");
    }

    /// <summary>Between two guesses, a link that does not work must not clear the count.</summary>
    [Theory]
    [InlineData(ConfirmPath)]
    [InlineData("/app/api/registration/confirm")]
    [Requirement("NFR-10")]
    public async Task Links_that_do_not_work_count_as_well(string path)
    {
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            using var response = await visitor.PostAsync(path, new LinkDto(_user.Id, NewEmail, "AAAA", AgFieldHubFactory.Password));
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InvalidLink");
        }

        using var slowed = await visitor.PostAsync(path, new LinkDto(_user.Id, NewEmail, "AAAA", AgFieldHubFactory.Password));
        await AssertProblemAsync(slowed, HttpStatusCode.TooManyRequests, "TooManyAttempts");
    }

    /// <summary>The right password of a locked account is not called wrong; the answer says how long to wait.</summary>
    [Theory]
    [InlineData("link")]
    [InlineData("address")]
    [InlineData("password")]
    [InlineData("deletion")]
    [Requirement("NFR-10")]
    public async Task A_locked_account_is_told_to_wait(string where)
    {
        await AskAsync(NewEmail);
        var link = LinkOf(await MailToAsync(NewEmail));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
            var user = (await users.FindByIdAsync(_user.Id.ToString()))!;
            await users.SetLockoutEndDateAsync(user, _factory.Clock.GetUtcNow().AddMinutes(5));
        }

        const string currentPassword = AgFieldHubFactory.Password;
        using var response = where switch
        {
            "link" => await _client.PostAsync(ConfirmPath, link),
            "address" => await _client.PutAsync("/app/api/account/email", new { email = NewEmail, currentPassword }),
            "password" => await _client.PutAsync("/app/api/account/password", new { currentPassword, newPassword = "a new and uncommon password" }),
            _ => await _client.PostAsync("/app/api/account/deletion", new { currentPassword }),
        };

        await AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "TooManyAttempts");
        Assert.Equal(TimeSpan.FromMinutes(5), response.Headers.RetryAfter!.Delta);
        Assert.Equal(_user.Email, (await _client.OpenAsync()).Account!.Email);
    }

    [Theory]
    [InlineData("en", "was changed", "contact the person who runs the server")]
    [InlineData("de", "wurde geändert", "wenden Sie sich an die Person, die den Server betreibt")]
    public async Task The_old_address_is_told_about_the_change_and_its_earlier_links_end(string language, string subject, string advice)
    {
        (await _client.PutAsync("/app/api/account/preferences", new { language, unitSystem = "Metric", colorScheme = "Auto" })).EnsureSuccessStatusCode();
        string reset;
        await AskAsync(NewEmail);
        var link = LinkOf(await MailToAsync(NewEmail));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            reset = (await scope.ServiceProvider.GetRequiredService<IAccountStore>().CreatePasswordResetTokenAsync(_user.Id, Cancellation))!;
        }

        Assert.DoesNotContain(_smtp.Mails, mail => mail.To.Contains(_user.Email));
        using (var confirmed = await _client.PostAsync(ConfirmPath, link))
        {
            Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        }

        var notice = await MailToAsync(_user.Email);
        Assert.Contains(subject, notice.Subject, StringComparison.Ordinal);
        Assert.Contains(NewEmail, notice.Text, StringComparison.Ordinal);
        Assert.Contains(advice, notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", notice.Text, StringComparison.Ordinal);
        await using var check = _factory.Services.CreateAsyncScope();
        Assert.Equal(
            PasswordResetResult.InvalidLink,
            (await check.ServiceProvider.GetRequiredService<IAccountStore>()
                .ResetPasswordAsync(_user.Id, reset, "a new and uncommon password", Cancellation)).Result);
    }

    [Fact]
    public async Task An_address_written_with_other_capitals_sends_no_notice()
    {
        var capitals = _user.Email.ToUpperInvariant();
        await AskAsync(capitals);
        using (var confirmed = await _client.PostAsync(ConfirmPath, LinkOf(await MailToAsync(capitals))))
        {
            Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        }

        Assert.Equal(capitals, (await _client.OpenAsync()).Account!.Email);
        // Mails go out in order: once this one is there, an earlier one would be too.
        await AskAsync("last@example.com");
        await MailToAsync("last@example.com");
        Assert.Equal(2, _smtp.Mails.Count);
    }

    private async Task<EmailChangeDto> AskAsync(string email)
    {
        using var response = await _client.PutAsync("/app/api/account/email", new { email, currentPassword = AgFieldHubFactory.Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EmailChangeDto>(WebClient.Json, Cancellation))!;
    }

    /// <summary>Waits for the mail to the address: it is sent after the answer.</summary>
    private async Task<ReceivedMail> MailToAsync(string address)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (_smtp.Mails.FirstOrDefault(mail => mail.To.Contains(address)) is { } mail)
            {
                return mail;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        throw new InvalidOperationException($"No mail to {address} arrived.");
    }

    /// <summary>The request the page of the link sends, with the right password.</summary>
    private static LinkDto LinkOf(ReceivedMail mail)
    {
        var text = Unwrap(mail.Text);
        var start = text.LastIndexOf("http", text.IndexOf("/confirm-email#", StringComparison.Ordinal), StringComparison.Ordinal);
        var link = text[start..].Split('\n', ' ')[0].Trim();
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(link).Fragment.TrimStart('#'));
        return new LinkDto(Guid.Parse(query["user"]!), query["email"]!, query["token"]!, AgFieldHubFactory.Password);
    }

    private static string Unwrap(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    private sealed record EmailChangeDto(AccountDto Account, bool ConfirmationSent);

    private sealed record AccountDto(string Email);

    private sealed record LinkDto(Guid UserId, string Email, string Token, string Password);
}
