using System.Net;
using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Changing the email address and the password in the settings (UI-09, ADR-0018).</summary>
[Requirement("UI-09")]
public sealed class CredentialTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private const string NewPassword = "a new and long password";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_email_address_changes_and_is_the_new_login_while_other_sessions_stay()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        using var other = await factory.CreateLoggedInClientAsync(user);
        var email = $"{Guid.NewGuid():N}@example.com";

        using var response = await client.PutAsync("/app/api/account/email", new { email, currentPassword = AgFieldHubFactory.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(email, (await response.Content.ReadFromJsonAsync<AccountDto>(WebClient.Json, Cancellation))!.Email);
        Assert.Equal(email, (await other.OpenAsync()).Account!.Email);
        using var oldLogin = await factory.CreateWebClient().LoginAsync(user.Email, AgFieldHubFactory.Password);
        using var newLogin = await factory.CreateWebClient().LoginAsync(email, AgFieldHubFactory.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Theory]
    [InlineData("wrong password", "WrongPassword")]
    [InlineData("invalid address", "InvalidEmail")]
    [InlineData("taken address", "EmailTaken")]
    public async Task An_email_change_is_refused_with_a_reason(string kind, string code)
    {
        var user = await factory.AddUserAsync();
        var taken = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var (email, password) = kind switch
        {
            "wrong password" => ($"{Guid.NewGuid():N}@example.com", "not the password at all"),
            "invalid address" => ("not an address", AgFieldHubFactory.Password),
            _ => (taken.Email.ToUpperInvariant(), AgFieldHubFactory.Password),
        };

        using var response = await client.PutAsync("/app/api/account/email", new { email, currentPassword = password });

        Assert.Equal(code == "EmailTaken" ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(user.Email, (await client.OpenAsync()).Account!.Email);
    }

    /// <summary>A password change ends all other sessions; this one continues, with a new session (ADR-0018).</summary>
    [Fact]
    public async Task The_password_changes_and_ends_the_other_sessions()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        using var other = await factory.CreateLoggedInClientAsync(user);

        using var response = await client.PutAsync(
            "/app/api/account/password", new { currentPassword = AgFieldHubFactory.Password, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await other.OpenAsync()).Account);
        Assert.NotNull((await client.OpenAsync()).Account);
        // The current session still changes data, with the antiforgery token of its new session.
        using var preferences = await client.PutAsync("/app/api/account/preferences", new { unitSystem = "Metric", colorScheme = "Auto" });
        Assert.Equal(HttpStatusCode.OK, preferences.StatusCode);
        using var oldLogin = await factory.CreateWebClient().LoginAsync(user.Email, AgFieldHubFactory.Password);
        using var newLogin = await factory.CreateWebClient().LoginAsync(user.Email, NewPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Theory]
    [InlineData("not the password at all", NewPassword, "WrongPassword")]
    [InlineData(AgFieldHubFactory.Password, "too short", "PasswordTooShort")]
    [InlineData(AgFieldHubFactory.Password, "passwordpassword", "PasswordTooCommon")]
    public async Task A_password_change_is_refused_with_a_reason(string current, string next, string code)
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        using var other = await factory.CreateLoggedInClientAsync(user);

        using var response = await client.PutAsync("/app/api/account/password", new { currentPassword = current, newPassword = next });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.NotNull((await other.OpenAsync()).Account);
        using var login = await factory.CreateWebClient().LoginAsync(user.Email, AgFieldHubFactory.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    /// <summary>The settings cannot be used to guess the password faster than the login (NFR-10).</summary>
    [Fact]
    [Requirement("NFR-10")]
    public async Task Repeated_wrong_passwords_are_slowed_down_like_logins()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var codes = new List<string>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.PutAsync(
                "/app/api/account/password", new { currentPassword = $"wrong password {attempt}", newPassword = NewPassword });
            codes.Add((await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }

        Assert.Equal("TooManyAttempts", codes[^1]);
        Assert.Contains("WrongPassword", codes);
    }

    private sealed record AccountDto(string Email);
}
