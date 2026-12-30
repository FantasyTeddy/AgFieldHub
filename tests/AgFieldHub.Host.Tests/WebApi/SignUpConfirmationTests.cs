using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>With email set up, a signed-up address must be confirmed with a link by mail before the account can log in (ACC-02).</summary>
[Requirement("ACC-02")]
public sealed class SignUpConfirmationTests : IAsyncLifetime
{
    private const string Email = "new.farmer@example.com";
    private const string Password = "the password of a new farmer";

    private readonly AgFieldHubFactory _factory = new();
    private readonly FakeSmtpServer _smtp = new();
    private WebClient _admin = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var admin = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        _admin = await _factory.CreateLoggedInClientAsync(admin);
        using var open = await _admin.PutAsync("/app/api/admin/settings/registration", new { open = true });
        Assert.Equal(HttpStatusCode.NoContent, open.StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Signing_up_sends_a_link_in_the_language_of_the_page_and_does_not_log_in()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        var result = await SignUpAsync(visitor, "de");

        Assert.True(result.ConfirmationSent);
        Assert.Null(result.Session);
        Assert.Null((await visitor.OpenAsync()).Account);
        var mail = await MailToAsync(Email);
        Assert.Equal("Bestätigen Sie Ihr AgFieldHub-Konto", mail.Subject);
        Assert.Contains("/confirm-email#user=", Unwrap(mail.Text), StringComparison.Ordinal);
        Assert.True(Assert.Single(await UsersAsync(), user => user.Email == Email).ConfirmationPending);
    }

    [Fact]
    public async Task Before_the_confirmation_the_right_password_says_so_and_a_wrong_one_does_not()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");

        using (var right = await visitor.LoginAsync(Email, Password))
        {
            await AssertProblemAsync(right, HttpStatusCode.Forbidden, "EmailNotConfirmed");
        }

        using var wrong = await visitor.LoginAsync(Email, "a wrong password of some length");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Logging_in_before_the_confirmation_is_not_counted_as_guessing()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");

        for (var i = 0; i < FailureThrottle.FreeFailures + 2; i++)
        {
            using var refused = await visitor.LoginAsync(Email, Password);
            await AssertProblemAsync(refused, HttpStatusCode.Forbidden, "EmailNotConfirmed");
        }
    }

    [Fact]
    public async Task The_link_confirms_the_address_and_logs_in_once()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        var link = LinkOf(await MailToAsync(Email));

        using var browser = _factory.CreateWebClient();
        await browser.OpenAsync();
        using (var confirmed = await browser.PostAsync("/app/api/registration/confirm", link.With(Password)))
        {
            Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        }

        Assert.Equal(Email, (await browser.OpenAsync()).Account!.Email);
        Assert.False(Assert.Single(await UsersAsync(), user => user.Email == Email).ConfirmationPending);
        using (var login = await visitor.LoginAsync(Email, Password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using var again = _factory.CreateWebClient();
        await again.OpenAsync();
        using var second = await again.PostAsync("/app/api/registration/confirm", link.With(Password));
        await AssertProblemAsync(second, HttpStatusCode.BadRequest, "InvalidLink");
    }

    /// <summary>
    /// Whoever opens the link must know the password chosen at sign-up, so the owner of an address someone else signed up
    /// with is not logged in to that account (review of M4 part 2).
    /// </summary>
    [Fact]
    public async Task The_link_needs_the_password_chosen_at_sign_up()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        var link = LinkOf(await MailToAsync(Email));

        using var owner = _factory.CreateWebClient();
        await owner.OpenAsync();
        using (var wrong = await owner.PostAsync("/app/api/registration/confirm", link.With("the owner's own password")))
        {
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "WrongPassword");
        }

        Assert.Null((await owner.OpenAsync()).Account);
        Assert.True(Assert.Single(await UsersAsync(), user => user.Email == Email).ConfirmationPending);

        // The link still works for whoever signed up.
        using var right = await owner.PostAsync("/app/api/registration/confirm", link.With(Password));
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Wrong_passwords_at_the_link_are_slowed_down()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        var link = LinkOf(await MailToAsync(Email));

        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            using var wrong = await visitor.PostAsync("/app/api/registration/confirm", link.With($"guess number {i} of a password"));
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "WrongPassword");
        }

        using var slowed = await visitor.PostAsync("/app/api/registration/confirm", link.With(Password));
        await AssertProblemAsync(slowed, HttpStatusCode.TooManyRequests, "TooManyAttempts");
    }

    [Theory]
    [InlineData("tampered")]
    [InlineData("not base64")]
    [InlineData("other account")]
    public async Task A_broken_link_confirms_nothing(string broken)
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        var link = LinkOf(await MailToAsync(Email));
        var request = broken switch
        {
            "tampered" => link with { Token = link.Token[..^4] + "AAAA" },
            "not base64" => link with { Token = "!!" },
            _ => link with { UserId = Guid.CreateVersion7() },
        };

        using var response = await visitor.PostAsync("/app/api/registration/confirm", request.With(Password));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InvalidLink");
        Assert.Null((await visitor.OpenAsync()).Account);
        Assert.True(Assert.Single(await UsersAsync(), user => user.Email == Email).ConfirmationPending);
    }

    [Fact]
    [Requirement("ACC-07")]
    public async Task The_link_of_a_disabled_account_does_not_work()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        var link = LinkOf(await MailToAsync(Email));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().DisableAsync(link.UserId, Cancellation);
        }

        using var response = await visitor.PostAsync("/app/api/registration/confirm", link.With(Password));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InvalidLink");
    }

    [Fact]
    public async Task A_lost_link_is_sent_again_only_to_an_account_that_waits_for_it()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        await MailToAsync(Email);
        var confirmed = await _factory.AddUserAsync();

        foreach (var email in new[] { "nobody@example.com", confirmed.Email })
        {
            using var response = await visitor.PostAsync("/app/api/registration/confirmation", new { email, language = "en" });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using (var resent = await visitor.PostAsync("/app/api/registration/confirmation", new { email = Email.ToUpperInvariant(), language = "en" }))
        {
            Assert.Equal(HttpStatusCode.NoContent, resent.StatusCode);
        }

        // Mails go out in order: once the second link is there, any mail to the other addresses would be too.
        for (var attempt = 0; attempt < 100 && _smtp.Mails.Count(mail => mail.To.Contains(Email)) < 2; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        Assert.All(_smtp.Mails, mail => Assert.Equal([Email], mail.To));
        Assert.Equal(2, _smtp.Mails.Count);
        Assert.Equal("Confirm your AgFieldHub account", _smtp.Mails.Last().Subject);
    }

    [Fact]
    public async Task The_answer_to_a_request_for_the_link_does_not_wait_for_the_mail()
    {
        // As for a forgotten password: a slower answer would tell that an account waits for its confirmation.
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        await MailToAsync(Email);
        _smtp.Hold();

        using var response = await visitor
            .PostAsync("/app/api/registration/confirmation", new { email = Email, language = "en" })
            .WaitAsync(TimeSpan.FromSeconds(30), Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(_smtp.Mails);
        _smtp.Release();
        for (var attempt = 0; attempt < 100 && _smtp.Mails.Count < 2; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        Assert.Equal(2, _smtp.Mails.Count);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Many_requests_for_the_link_from_one_address_are_slowed_down()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            (await visitor.PostAsync("/app/api/registration/confirmation", new { email = $"someone{i}@example.com", language = "en" })).Dispose();
        }

        using var slowed = await visitor.PostAsync("/app/api/registration/confirmation", new { email = "one.more@example.com", language = "en" });
        await AssertProblemAsync(slowed, HttpStatusCode.TooManyRequests, "TooManyAttempts");
    }

    [Fact]
    [Requirement("ACC-05")]
    public async Task A_new_password_by_a_reset_link_confirms_the_address_too()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        await SignUpAsync(visitor, "en");
        var userId = LinkOf(await MailToAsync(Email)).UserId;

        using var linkResponse = await _admin.PostAsync($"/app/api/admin/users/{userId}/password-reset-link?send=false", null);
        var reset = (await linkResponse.Content.ReadFromJsonAsync<LinkDto>(WebClient.Json, Cancellation))!;
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(reset.Link).Fragment.TrimStart('#'));
        using (var response = await visitor.PostAsync(
            "/app/api/password-reset", new { userId, token = query["token"], password = "a new and uncommon password" }))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var browser = _factory.CreateWebClient();
        using var login = await browser.LoginAsync(Email, "a new and uncommon password");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Someone else may have signed up with this address, so the name entered then does not stay (FRM-07).
        Assert.Null((await browser.OpenAsync()).Account!.Name);
    }

    /// <summary>
    /// Signing up with an address that has an account gets the same answer as with a new one; the owner gets a mail in their
    /// language instead. So sign-up does not show which addresses have an account (review of M4 part 2).
    /// </summary>
    [Fact]
    public async Task A_taken_address_gets_the_same_answer_and_its_owner_a_mail()
    {
        await SetUpEmailAsync();
        var owner = await _factory.AddUserAsync();
        using (var ownerBrowser = await _factory.CreateLoggedInClientAsync(owner))
        {
            (await ownerBrowser.PutAsync("/app/api/account/preferences", new { language = "de", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        }

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using var response = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = owner.Email.ToUpperInvariant(), password = Password, language = "en" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<RegistrationResultDto>(WebClient.Json, Cancellation))!;
        Assert.True(result.ConfirmationSent);
        Assert.Null(result.Session);
        var mail = await MailToAsync(owner.Email);
        Assert.Equal("Ihr AgFieldHub-Konto", mail.Subject);
        Assert.DoesNotContain("#", mail.Text, StringComparison.Ordinal);
        using var login = await visitor.LoginAsync(owner.Email, Password);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Without_email_the_new_account_is_logged_in_at_once()
    {
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        var result = await SignUpAsync(visitor, "en");

        Assert.False(result.ConfirmationSent);
        Assert.Equal(Email, result.Session!.Account!.Email);
        Assert.Equal(Email, (await visitor.OpenAsync()).Account!.Email);
        Assert.False(Assert.Single(await UsersAsync(), user => user.Email == Email).ConfirmationPending);
    }

    private static async Task<RegistrationResultDto> SignUpAsync(WebClient visitor, string language)
    {
        using var response = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = Email, password = Password, language });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RegistrationResultDto>(WebClient.Json, Cancellation))!;
    }

    private async Task SetUpEmailAsync()
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = _smtp.Port,
            security = "None",
            senderAddress = "hub@example.com",
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<AdminUserDto[]> UsersAsync() =>
        (await _admin.GetJsonAsync<AdminUserPageDto>("/app/api/admin/users")).Users;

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

    /// <summary>The request the confirmation page sends: the account and the token after "#" in the link of the mail.</summary>
    private static ConfirmationDto LinkOf(ReceivedMail mail)
    {
        var text = Unwrap(mail.Text);
        var start = text.LastIndexOf("http", text.IndexOf("/confirm-email#", StringComparison.Ordinal), StringComparison.Ordinal);
        var link = text[start..].Split('\n', ' ')[0].Trim();
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(link).Fragment.TrimStart('#'));
        return new ConfirmationDto(Guid.Parse(query["user"]!), query["token"]!);
    }

    private static string Unwrap(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    private sealed record ConfirmationDto(Guid UserId, string Token)
    {
        /// <summary>The request of the confirmation page: the link's account and token, and the password typed in.</summary>
        public object With(string password) => new { UserId, Token, password };
    }

    private sealed record RegistrationResultDto(SessionDto? Session, bool ConfirmationSent);

    private sealed record SessionDto(AccountDto? Account);

    private sealed record AccountDto(string Email);

    private sealed record LinkDto(string Link, DateTimeOffset ExpiresAt);

    private sealed record AdminUserDto(Guid Id, string Email, bool ConfirmationPending);

    private sealed record AdminUserPageDto(AdminUserDto[] Users);
}
