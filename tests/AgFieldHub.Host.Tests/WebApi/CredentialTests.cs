using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Changing the email address and the password in the settings (UI-09, ADR-0018).</summary>
[Requirement("UI-09")]
public sealed class CredentialTests : IAsyncDisposable
{
    private const string NewPassword = "a new and long password";

    /// <summary>One server per test: all of them change the address, which is limited per client address.</summary>
    private readonly AgFieldHubFactory _factory = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task The_email_address_changes_and_is_the_new_login_while_other_sessions_stay()
    {
        var user = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);
        using var other = await _factory.CreateLoggedInClientAsync(user);
        var email = $"{Guid.NewGuid():N}@example.com";

        using var response = await client.PutAsync("/app/api/account/email", new { email, currentPassword = AgFieldHubFactory.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Without email set up, no link can be sent: the address changes at once.
        var result = (await response.Content.ReadFromJsonAsync<EmailChangeDto>(WebClient.Json, Cancellation))!;
        Assert.False(result.ConfirmationSent);
        Assert.Equal(email, result.Account.Email);
        Assert.Equal(email, (await other.OpenAsync()).Account!.Email);
        using var oldLogin = await _factory.CreateWebClient().LoginAsync(user.Email, AgFieldHubFactory.Password);
        using var newLogin = await _factory.CreateWebClient().LoginAsync(email, AgFieldHubFactory.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    /// <summary>A link to set a new password that was sent to the old address must not open the account any more.</summary>
    [Fact]
    public async Task Links_sent_to_the_old_address_stop_working_when_the_address_changes()
    {
        var user = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);
        await using var scope = _factory.Services.CreateAsyncScope();
        var token = await scope.ServiceProvider.GetRequiredService<IAccountStore>().CreatePasswordResetTokenAsync(user.Id, Cancellation);

        using (var change = await client.PutAsync(
            "/app/api/account/email", new { email = $"{Guid.NewGuid():N}@example.com", currentPassword = AgFieldHubFactory.Password }))
        {
            Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        }

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using var reset = await visitor.PostAsync("/app/api/password-reset", new { userId = user.Id, token, password = NewPassword });
        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
        Assert.Equal("InvalidLink", (await reset.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    [Theory]
    [InlineData("wrong password", "WrongPassword")]
    [InlineData("invalid address", "InvalidEmail")]
    [InlineData("taken address", "EmailTaken")]
    public async Task An_email_change_is_refused_with_a_reason(string kind, string code)
    {
        var user = await _factory.AddUserAsync();
        var taken = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);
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

    /// <summary>A password change ends all other sessions; this browser continues, with a new session (ADR-0018).</summary>
    [Fact]
    public async Task The_password_changes_and_ends_the_other_sessions()
    {
        var user = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);
        using var other = await _factory.CreateLoggedInClientAsync(user);

        using var response = await client.PutAsync(
            "/app/api/account/password", new { currentPassword = AgFieldHubFactory.Password, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await other.OpenAsync()).Account);
        Assert.NotNull((await client.OpenAsync()).Account);
        // The current session still changes data, with the antiforgery token of its new session.
        using var preferences = await client.PutAsync("/app/api/account/preferences", new { unitSystem = "Metric", colorScheme = "Auto" });
        Assert.Equal(HttpStatusCode.OK, preferences.StatusCode);
        using var oldLogin = await _factory.CreateWebClient().LoginAsync(user.Email, AgFieldHubFactory.Password);
        using var newLogin = await _factory.CreateWebClient().LoginAsync(user.Email, NewPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Theory]
    [InlineData("not the password at all", NewPassword, "WrongPassword")]
    [InlineData(AgFieldHubFactory.Password, "too short", "PasswordTooShort")]
    [InlineData(AgFieldHubFactory.Password, "passwordpassword", "PasswordTooCommon")]
    public async Task A_password_change_is_refused_with_a_reason(string current, string next, string code)
    {
        var user = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);
        using var other = await _factory.CreateLoggedInClientAsync(user);

        using var response = await client.PutAsync("/app/api/account/password", new { currentPassword = current, newPassword = next });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.NotNull((await other.OpenAsync()).Account);
        using var login = await _factory.CreateWebClient().LoginAsync(user.Email, AgFieldHubFactory.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    /// <summary>
    /// This browser continues with a new session id, so that a copy of its old session cookie no longer works (ADR-0018). It
    /// also holds when the session is due for renewal in the same request.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_copy_of_the_old_session_cookie_ends_with_the_password_change(bool renewalDue)
    {
        var user = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);
        using var copy = _factory.CreateWebClient();
        copy.Cookies.Add(client.Cookies.GetCookies(new Uri("http://localhost/")));
        Assert.NotNull((await copy.OpenAsync()).Account);
        if (renewalDue)
        {
            _factory.Clock.Advance(TimeSpan.FromMinutes(6));
        }

        using var response = await client.PutAsync(
            "/app/api/account/password", new { currentPassword = AgFieldHubFactory.Password, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await copy.OpenAsync()).Account);
        Assert.NotNull((await client.OpenAsync()).Account);
    }

    /// <summary>
    /// Wrong passwords in the settings and wrong logins count together, so the settings cannot be used to guess the
    /// password faster than the login (NFR-10).
    /// </summary>
    [Theory]
    [Requirement("NFR-10")]
    [InlineData(EmailPath)]
    [InlineData(PasswordPath)]
    public async Task Wrong_passwords_in_the_settings_are_slowed_down_together_with_wrong_logins(string path)
    {
        var user = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);

        // Three failures cost nothing; the fourth starts a waiting time.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var anonymous = _factory.CreateWebClient();
            using var login = await anonymous.LoginAsync(user.Email, $"wrong password {attempt}");
            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        }

        Assert.Equal("WrongPassword", (await ChangeAsync(client, path, "wrong password 3")).Code);
        Assert.Equal("TooManyAttempts", (await ChangeAsync(client, path, "wrong password 4")).Code);
    }

    /// <summary>Wrong passwords in the settings lock the account like wrong logins (ADR-0018, NFR-10).</summary>
    [Theory]
    [Requirement("NFR-10")]
    [InlineData(EmailPath)]
    [InlineData(PasswordPath)]
    public async Task Wrong_passwords_in_the_settings_lock_the_account(string path)
    {
        var user = await _factory.AddUserAsync();
        using var client = await _factory.CreateLoggedInClientAsync(user);

        // Identity locks an account after 10 wrong passwords (ADR-0018).
        for (var failure = 0; failure < 10; failure++)
        {
            var password = $"wrong password {failure}";
            Assert.Equal("WrongPassword", await RetryAfterAsync(_factory, () => ChangeAsync(client, path, password)));
        }

        // Now even the right password is refused, in the settings as at login. The settings say how long the lock lasts: it is
        // longer than any other waiting time.
        _factory.Clock.Advance(FailureThrottle.MaximumDelay);
        var locked = await ChangeAsync(client, path, AgFieldHubFactory.Password);
        Assert.Equal("TooManyAttempts", locked.Code);
        Assert.Equal(TimeSpan.FromMinutes(5) - FailureThrottle.MaximumDelay, TimeSpan.FromSeconds(locked.RetryAfterSeconds!.Value));
        using var anonymous = _factory.CreateWebClient();
        Assert.Equal("InvalidLogin", await RetryAfterAsync(_factory, async () =>
        {
            using var login = await anonymous.LoginAsync(user.Email, AgFieldHubFactory.Password);
            return login.IsSuccessStatusCode ? new ApiErrorDto("LoggedIn") : await ErrorAsync(login);
        }));
        Assert.Equal(user.Email, (await client.OpenAsync()).Account!.Email);

        // After that time, it works again.
        _factory.Clock.Advance(TimeSpan.FromSeconds(locked.RetryAfterSeconds.Value));
        Assert.Equal("Changed", (await ChangeAsync(client, path, AgFieldHubFactory.Password)).Code);
    }

    private const string EmailPath = "/app/api/account/email";
    private const string PasswordPath = "/app/api/account/password";

    /// <summary>Tries a change with the given current password and returns the error, or "Changed".</summary>
    private static async Task<ApiErrorDto> ChangeAsync(WebClient client, string path, string currentPassword)
    {
        object body = path == EmailPath
            ? new { email = $"{Guid.NewGuid():N}@example.com", currentPassword }
            : new { currentPassword, newPassword = NewPassword };
        using var response = await client.PutAsync(path, body);
        return response.IsSuccessStatusCode ? new ApiErrorDto("Changed") : await ErrorAsync(response);
    }

    private static async Task<ApiErrorDto> ErrorAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!;

    /// <summary>Runs an attempt, waiting out the login throttle on the test clock, and returns its result's code.</summary>
    private static async Task<string> RetryAfterAsync(AgFieldHubFactory factory, Func<Task<ApiErrorDto>> attempt)
    {
        while (true)
        {
            var error = await attempt();
            if (error.Code != "TooManyAttempts")
            {
                return error.Code;
            }

            factory.Clock.Advance(TimeSpan.FromSeconds(error.RetryAfterSeconds!.Value));
        }
    }

    private sealed record EmailChangeDto(AccountDto Account, bool ConfirmationSent);

    private sealed record AccountDto(string Email);
}
