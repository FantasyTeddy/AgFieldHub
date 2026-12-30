using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Signing up without an invitation: closed by default, opened by the admin (ACC-02).</summary>
[Requirement("ACC-02")]
public sealed class RegistrationTests : IAsyncLifetime
{
    private const string Password = "the password of a new farmer";

    private readonly AgFieldHubFactory _factory = new();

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
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task With_the_default_setting_nobody_can_sign_up_without_an_invitation()
    {
        using var visitor = _factory.CreateWebClient();
        Assert.False((await visitor.OpenAsync()).RegistrationOpen);
        Assert.False((await _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).RegistrationOpen);

        using var response = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = "new@example.com", password = Password });

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "RegistrationClosed");
        using var login = await visitor.LoginAsync("new@example.com", Password);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Once_opened_anyone_signs_up_and_is_logged_in_as_a_user()
    {
        await SetOpenAsync(true);
        using var visitor = _factory.CreateWebClient();
        Assert.True((await visitor.OpenAsync()).RegistrationOpen);

        using (var response = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = "new@example.com", password = Password }))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var account = (await visitor.OpenAsync()).Account!;
        Assert.Equal("new@example.com", account.Email);
        Assert.False(account.IsAdmin);

        using var again = _factory.CreateWebClient();
        await again.OpenAsync();
        using var taken = await again.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = "NEW@example.com", password = Password });
        await AssertProblemAsync(taken, HttpStatusCode.Conflict, "EmailTaken");
    }

    [Fact]
    public async Task Closing_sign_up_again_refuses_it()
    {
        await SetOpenAsync(true);
        await SetOpenAsync(false);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        using var response = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = "late@example.com", password = Password });

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "RegistrationClosed");
    }

    [Fact]
    public async Task Signing_up_ends_an_open_invitation_of_the_address()
    {
        (await _admin.PostAsync("/app/api/admin/invitations", new { email = "invited@example.com" })).Dispose();
        await SetOpenAsync(true);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        (await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = "invited@example.com", password = Password })).Dispose();

        Assert.Empty(await _admin.GetJsonAsync<object[]>("/app/api/admin/invitations"));
    }

    [Theory]
    [InlineData("not an address", Password, "InvalidEmail")]
    [InlineData("short@example.com", "too short", "PasswordTooShort")]
    public async Task The_address_and_password_rules_apply(string email, string password, string code)
    {
        await SetOpenAsync(true);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        using var response = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email, password });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, code);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Many_sign_ups_from_one_address_are_slowed_down()
    {
        await SetOpenAsync(true);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        // The free attempts, and one more after which the address has to wait; successful ones count too.
        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            using var created = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = $"farmer{i}@example.com", password = Password });
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
            await visitor.OpenAsync();
        }

        using var slowed = await visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = "one.more@example.com", password = Password });
        await AssertProblemAsync(slowed, HttpStatusCode.TooManyRequests, "TooManyAttempts");
    }

    /// <summary>Requests sent in parallel do not all pass before the first is counted (review of M4 part 2).</summary>
    [Fact]
    [Requirement("NFR-10")]
    public async Task Sign_ups_sent_in_parallel_are_slowed_down_too()
    {
        await SetOpenAsync(true);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i =>
            visitor.PostAsync("/app/api/registration", new { name = "Ann Newcomer", email = $"parallel{i}@example.com", password = Password })));

        Assert.InRange(responses.Count(response => response.StatusCode == HttpStatusCode.OK), 1, FailureThrottle.FreeFailures + 1);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task Only_admins_open_sign_up()
    {
        var user = await _factory.AddUserAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        using var response = await browser.PutAsync("/app/api/admin/settings/registration", new { open = true });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False((await browser.OpenAsync()).RegistrationOpen);
    }

    private async Task SetOpenAsync(bool open)
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/registration", new { open });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    private sealed record SettingsDto(bool RegistrationOpen, bool EmailConfigured);
}
