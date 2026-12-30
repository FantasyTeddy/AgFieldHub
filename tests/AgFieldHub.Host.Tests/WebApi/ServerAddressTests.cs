using System.Net;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>
/// The server address for links in mails (ACC-05). An anonymous request chooses its own Host header; a link built from it
/// would carry a reset token to another site (review of M4 part 2).
/// </summary>
[Requirement("ACC-05")]
public sealed class ServerAddressTests : IAsyncLifetime
{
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
        _admin.Host = "hub.example.com:8080";
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task The_first_admin_visit_stores_the_address_and_a_later_one_does_not_change_it()
    {
        Assert.Equal("http://hub.example.com:8080", (await SettingsAsync()).ServerAddress);

        _admin.Host = "somewhere.else";
        Assert.Equal("http://hub.example.com:8080", (await SettingsAsync()).ServerAddress);
    }

    [Fact]
    public async Task A_forged_host_does_not_change_the_link_of_a_reset_mail()
    {
        await SetUpEmailAsync();
        await SetAddressAsync("https://hub.example.com/farm/");
        using var attacker = _factory.CreateWebClient();
        attacker.Host = "evil.example";
        await attacker.OpenAsync();

        (await attacker.PostAsync("/app/api/password-reset/request", new { email = _adminUser.Email, language = "en" })).Dispose();

        var mail = await MailToAsync(_adminUser.Email);
        Assert.Contains("https://hub.example.com/farm/reset-password#user=", mail.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", mail.Raw, StringComparison.Ordinal);
    }

    [Fact]
    [Requirement("ACC-02")]
    public async Task A_forged_host_does_not_change_the_link_of_a_confirmation_mail()
    {
        await SetUpEmailAsync();
        (await _admin.PutAsync("/app/api/admin/settings/registration", new { open = true })).Dispose();
        using var attacker = _factory.CreateWebClient();
        attacker.Host = "evil.example";
        await attacker.OpenAsync();

        (await attacker.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = "new@example.com", password = "the password of a new farmer", language = "en" })).Dispose();
        (await attacker.PostAsync("/app/api/registration/confirmation", new { email = "new@example.com", language = "en" })).Dispose();

        for (var attempt = 0; attempt < 100 && _smtp.Mails.Count < 2; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        Assert.Equal(2, _smtp.Mails.Count);
        Assert.All(_smtp.Mails, mail => Assert.Contains("http://hub.example.com:8080/confirm-email#user=", mail.Text, StringComparison.Ordinal));
        Assert.All(_smtp.Mails, mail => Assert.DoesNotContain("evil.example", mail.Raw, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_a_stored_address_an_anonymous_request_sends_no_link()
    {
        // Email set up without the admin area, so no admin request has stored an address.
        await using var fresh = new AgFieldHubFactory();
        var user = await fresh.AddUserAsync();
        await using (var scope = fresh.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<EmailSetup>().SaveAsync(
                new EmailInput("127.0.0.1", _smtp.Port, SmtpSecurity.None, null, null, "hub@example.com", null), Cancellation));
        }

        using var attacker = fresh.CreateWebClient();
        attacker.Host = "evil.example";
        await attacker.OpenAsync();
        using var response = await attacker.PostAsync("/app/api/password-reset/request", new { email = user.Email, language = "en" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Cancellation);
        Assert.Empty(_smtp.Mails);
    }

    [Theory]
    [InlineData("https://Hub.Example.com/", "https://hub.example.com")]
    [InlineData(" http://192.168.1.20:5000/agfieldhub/ ", "http://192.168.1.20:5000/agfieldhub")]
    public async Task The_admin_changes_the_address(string entered, string stored)
    {
        await SetAddressAsync(entered);

        Assert.Equal(stored, (await SettingsAsync()).ServerAddress);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hub.example.com")]
    [InlineData("ftp://hub.example.com")]
    [InlineData("https://hub.example.com/?a=1")]
    [InlineData("https://hub.example.com/#top")]
    [InlineData("https://user:secret@hub.example.com")]
    public async Task Addresses_that_are_not_a_web_address_are_refused(string entered)
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/server-address", new { address = entered });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("InvalidServerAddress", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal("http://hub.example.com:8080", (await SettingsAsync()).ServerAddress);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task Only_admins_change_the_address()
    {
        using var user = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());

        using var response = await user.PutAsync("/app/api/admin/settings/server-address", new { address = "https://evil.example" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private Task<SettingsDto> SettingsAsync() => _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings");

    private async Task SetAddressAsync(string address)
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/server-address", new { address });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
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

    private sealed record SettingsDto(string? ServerAddress);
}
