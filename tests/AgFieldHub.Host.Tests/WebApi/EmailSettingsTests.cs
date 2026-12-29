using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Setting up email in the admin area, with a test mail (ACC-05, ACC-07).</summary>
[Requirement("ACC-05")]
public sealed class EmailSettingsTests : IAsyncLifetime
{
    private const string SmtpPassword = "the password at the mail server";

    private readonly AgFieldHubFactory _factory = new();
    private readonly FakeSmtpServer _smtp = new();
    private TestUser _adminUser = null!;
    private WebClient _admin = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _adminUser = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(_adminUser.Id, true, Cancellation);
        }

        _admin = await _factory.CreateLoggedInClientAsync(_adminUser);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task A_test_mail_reaches_the_admin_through_the_configured_server_with_its_login()
    {
        await SaveAsync(SmtpPassword);

        using var response = await _admin.PostAsync("/app/api/admin/settings/email/test", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var mail = Assert.Single(_smtp.Mails);
        Assert.Equal([_adminUser.Email], mail.To);
        Assert.Equal("hub@example.com", mail.From);
        Assert.Equal("AgFieldHub test email", mail.Subject);
        Assert.Contains("http://localhost", mail.Text, StringComparison.Ordinal);
        Assert.Equal(("hub-user", SmtpPassword), Assert.Single(_smtp.Logins));
    }

    [Fact]
    public async Task The_settings_are_shown_without_the_password_which_is_stored_encrypted()
    {
        await SaveAsync(SmtpPassword);

        using var response = await _admin.GetAsync("/app/api/admin/settings");
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        var settings = (await _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).Email!;

        Assert.DoesNotContain(SmtpPassword, text, StringComparison.Ordinal);
        Assert.True(settings.PasswordSet);
        Assert.Equal("127.0.0.1", settings.Host);
        Assert.Equal("None", settings.Security);
        await using var scope = _factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().ServerSettings.SingleAsync(Cancellation);
        Assert.NotNull(stored.SmtpPasswordProtected);
        Assert.DoesNotContain(SmtpPassword, stored.SmtpPasswordProtected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_without_a_password_keeps_the_stored_one()
    {
        await SaveAsync(SmtpPassword);
        await SaveAsync(password: null, senderName: "Hof Meier");

        (await _admin.PostAsync("/app/api/admin/settings/email/test", null)).Dispose();

        Assert.Equal(("hub-user", SmtpPassword), Assert.Single(_smtp.Logins));
        Assert.Equal("Hof Meier", (await _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).Email!.SenderName);
    }

    /// <summary>
    /// The stored password stays only for the same server and user: whoever changes the server must enter it again, so it
    /// cannot be sent to another server (review of M4 part 2).
    /// </summary>
    [Theory]
    [InlineData("another.host.example", "hub-user", false)]
    [InlineData("127.0.0.1", "another-user", false)]
    [InlineData("127.0.0.1", "hub-user", true)]
    public async Task A_changed_server_or_user_needs_the_password_again(string host, string user, bool kept)
    {
        await SaveAsync(SmtpPassword);

        using (var response = await _admin.PutAsync("/app/api/admin/settings/email", new
        {
            host,
            port = _smtp.Port + 1,
            security = "None",
            user,
            password = (string?)null,
            senderAddress = "hub@example.com",
        }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(kept, (await _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).Email!.PasswordSet);
    }

    [Fact]
    public async Task A_refusing_mail_server_is_reported_with_its_reason()
    {
        await SaveAsync(SmtpPassword);
        _smtp.RefuseRecipients = "550 5.1.1 Mailbox unknown";

        using var response = await _admin.PostAsync("/app/api/admin/settings/email/test", null);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var error = (await response.Content.ReadFromJsonAsync<ErrorDto>(WebClient.Json, Cancellation))!;
        Assert.Equal("EmailFailed", error.Code);
        Assert.Contains("Mailbox unknown", error.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    /// Settings the mail server does not support, such as STARTTLS (this one never offers it) or a login at a relay without
    /// one, are reported with the reason, like any other failure.
    /// </summary>
    [Theory]
    [InlineData("StartTls", null)]
    [InlineData("None", "hub-user")]
    public async Task Settings_the_mail_server_does_not_support_are_reported(string security, string? user)
    {
        _smtp.OfferLogin = false;
        await SaveAsync(SmtpPassword, security: security, user: user);

        using var response = await _admin.PostAsync("/app/api/admin/settings/email/test", null);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var error = (await response.Content.ReadFromJsonAsync<ErrorDto>(WebClient.Json, Cancellation))!;
        Assert.Equal("EmailFailed", error.Code);
        Assert.Contains("does not support", error.Detail, StringComparison.Ordinal);
    }

    /// <summary>Someone who redirects the connection to a server of their own gets neither the password nor the mail.</summary>
    [Theory]
    [InlineData("StartTls")]
    [InlineData("Tls")]
    public async Task A_mail_server_with_an_untrusted_certificate_gets_no_login_and_no_mail(string security)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var selfSigned = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Windows needs the key in this form to serve TLS with it.
        using var certificate = X509CertificateLoader.LoadPkcs12(selfSigned.Export(X509ContentType.Pkcs12), null);
        _smtp.Certificate = certificate;
        _smtp.EncryptFromStart = security == "Tls";
        await SaveAsync(SmtpPassword, security: security);

        using var response = await _admin.PostAsync("/app/api/admin/settings/email/test", null);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var error = (await response.Content.ReadFromJsonAsync<ErrorDto>(WebClient.Json, Cancellation))!;
        Assert.Equal("EmailFailed", error.Code);
        Assert.Contains("certificate", error.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_smtp.Logins);
        Assert.Empty(_smtp.Mails);
    }

    /// <summary>A mail sent after the answer that fails the same way is logged; the server keeps running.</summary>
    [Fact]
    public async Task A_failing_mail_after_the_answer_does_not_stop_the_server()
    {
        _smtp.OfferLogin = false;
        await SaveAsync(SmtpPassword, security: "StartTls", user: null);
        var lifetime = _factory.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>();
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        using (var response = await visitor.PostAsync("/app/api/password-reset/request", new { email = _adminUser.Email, language = "en" }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        // Then a mail that works: once it has arrived, the failed one was handled before it.
        await SaveAsync(SmtpPassword, user: null);
        using (var test = await _admin.PostAsync("/app/api/admin/settings/email/test", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, test.StatusCode);
        }

        (await visitor.PostAsync("/app/api/password-reset/request", new { email = _adminUser.Email, language = "en" })).Dispose();
        for (var attempt = 0; attempt < 100 && _smtp.Mails.Count < 2; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        Assert.Equal(2, _smtp.Mails.Count);
        Assert.False(lifetime.ApplicationStopping.IsCancellationRequested);
    }

    [Theory]
    [InlineData("", 25, "hub@example.com")]
    [InlineData("127.0.0.1", 0, "hub@example.com")]
    [InlineData("127.0.0.1", 25, "not an address")]
    public async Task Incomplete_settings_are_refused(string host, int port, string sender)
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/email", new
        {
            host,
            port,
            security = "None",
            user = (string?)null,
            password = (string?)null,
            senderAddress = sender,
            senderName = (string?)null,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).EmailConfigured);
    }

    [Fact]
    public async Task Switched_off_email_is_not_set_up_and_sends_nothing()
    {
        await SaveAsync(SmtpPassword);

        (await _admin.DeleteAsync("/app/api/admin/settings/email")).Dispose();
        using var response = await _admin.PostAsync("/app/api/admin/settings/email/test", null);

        Assert.False((await _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).EmailConfigured);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_smtp.Mails);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task Only_admins_set_up_email()
    {
        var user = await _factory.AddUserAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        using var response = await browser.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = _smtp.Port,
            security = "None",
            senderAddress = "hub@example.com",
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task SaveAsync(string? password, string? senderName = null, string security = "None", string? user = "hub-user")
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = _smtp.Port,
            security,
            user,
            password,
            senderAddress = "hub@example.com",
            senderName,
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private sealed record SettingsDto(bool RegistrationOpen, bool EmailConfigured, EmailDto? Email);

    private sealed record EmailDto(string Host, int Port, string Security, string? User, bool PasswordSet, string SenderAddress, string? SenderName);

    private sealed record ErrorDto(string Code, string? Detail);
}
