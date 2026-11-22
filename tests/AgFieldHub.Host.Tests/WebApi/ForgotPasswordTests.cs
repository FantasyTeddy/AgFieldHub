using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>A forgotten password: a reset link by email, without telling whether an account exists (ACC-05).</summary>
[Requirement("ACC-05")]
public sealed class ForgotPasswordTests : IAsyncLifetime
{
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
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task With_email_set_up_an_account_gets_a_link_in_the_language_of_the_page()
    {
        await SetUpEmailAsync();
        var user = await _factory.AddUserAsync();
        using var visitor = _factory.CreateWebClient();
        Assert.True((await visitor.OpenAsync()).PasswordResetByEmail);

        using var response = await visitor.PostAsync("/app/api/password-reset/request", new { email = user.Email.ToUpperInvariant(), language = "de" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var mail = await MailToAsync(user.Email);
        Assert.Equal("Neues Passwort für AgFieldHub", mail.Subject);
        Assert.Contains("/reset-password#user=", mail.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_answer_does_not_wait_for_the_mail()
    {
        // Waiting for the mail server would make the answer slower for addresses with an account, which would tell them
        // apart. The mail server holds back the mail; the answer must come anyway.
        await SetUpEmailAsync();
        var user = await _factory.AddUserAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        _smtp.Hold();

        using var response = await visitor
            .PostAsync("/app/api/password-reset/request", new { email = user.Email, language = "en" })
            .WaitAsync(TimeSpan.FromSeconds(30), Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(_smtp.Mails);
        _smtp.Release();
        await MailToAsync(user.Email);
    }

    [Fact]
    public async Task Unknown_and_disabled_addresses_get_the_same_answer_and_no_mail()
    {
        await SetUpEmailAsync();
        var disabled = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().DisableAsync(disabled.Id, Cancellation);
        }

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        foreach (var email in new[] { "nobody@example.com", disabled.Email })
        {
            using var response = await visitor.PostAsync("/app/api/password-reset/request", new { email, language = "en" });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        // A known address afterwards: once its mail is there, the earlier ones would have been sent before it.
        var user = await _factory.AddUserAsync();
        (await visitor.PostAsync("/app/api/password-reset/request", new { email = user.Email, language = "en" })).Dispose();
        await MailToAsync(user.Email);
        Assert.Equal([user.Email], Assert.Single(_smtp.Mails).To);
    }

    [Fact]
    public async Task Without_email_nothing_is_offered_or_sent()
    {
        var user = await _factory.AddUserAsync();
        using var visitor = _factory.CreateWebClient();
        Assert.False((await visitor.OpenAsync()).PasswordResetByEmail);

        using var response = await visitor.PostAsync("/app/api/password-reset/request", new { email = user.Email, language = "en" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Cancellation);
        Assert.Empty(_smtp.Mails);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Many_requests_from_one_address_are_slowed_down()
    {
        await SetUpEmailAsync();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            (await visitor.PostAsync("/app/api/password-reset/request", new { email = $"someone{i}@example.com", language = "en" })).Dispose();
        }

        using var slowed = await visitor.PostAsync("/app/api/password-reset/request", new { email = "one.more@example.com", language = "en" });
        Assert.Equal(HttpStatusCode.TooManyRequests, slowed.StatusCode);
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
}
