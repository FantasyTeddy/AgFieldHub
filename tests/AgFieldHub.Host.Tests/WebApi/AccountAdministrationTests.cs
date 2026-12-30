using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Disabling accounts and the admin role (ACC-03, ACC-07).</summary>
[Requirement("ACC-07")]
public sealed class AccountAdministrationTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new() { ConnectionAddress = IPAddress.Parse("192.0.2.10") };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task A_disabled_user_is_told_so_only_with_the_right_password()
    {
        var user = await _factory.AddUserAsync();
        Assert.Equal(RoleChangeResult.Changed, await AdministrationAsync(admin => admin.DisableAsync(user.Id, Cancellation)));

        // Also when the user tries again and again: the right password is not counted as a failed attempt (NFR-10).
        using var browser = _factory.CreateWebClient();
        for (var attempt = 0; attempt < FailureThrottle.FreeFailures + 2; attempt++)
        {
            using var right = await browser.LoginAsync(user.Email, AgFieldHubFactory.Password);
            Assert.Equal(HttpStatusCode.Forbidden, right.StatusCode);
            Assert.Equal("AccountDisabled", (await right.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }

        using var wrong = await browser.LoginAsync(user.Email, "a wrong password of some length");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal("InvalidLogin", (await wrong.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    [Fact]
    public async Task Disabling_ends_the_sessions_at_once_and_enabling_lets_the_user_log_in_again()
    {
        var user = await _factory.AddUserAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        await AdministrationAsync(admin => admin.DisableAsync(user.Id, Cancellation));

        Assert.Null((await browser.OpenAsync()).Account);

        Assert.Equal(RoleChangeResult.Changed, await AdministrationAsync(admin => admin.EnableAsync(user.Id, Cancellation)));
        using var again = await _factory.CreateLoggedInClientAsync(user);
        Assert.NotNull((await again.OpenAsync()).Account);
    }

    [Fact]
    public async Task A_session_made_while_the_account_was_disabled_is_not_accepted()
    {
        var user = await _factory.AddUserAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        // As if the login had checked the password just before the account was disabled: the session row stays.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountStore>().SetDisabledAsync(user.Id, DateTimeOffset.UtcNow, Cancellation);
        }

        Assert.Null((await browser.OpenAsync()).Account);
    }

    [Fact]
    public async Task The_devices_of_a_disabled_user_are_refused_without_slowing_down_other_devices()
    {
        var device = await _factory.AddUserWithDeviceAsync();
        using var client = _factory.CreateClient(device);
        await AdministrationAsync(admin => admin.DisableAsync(device.UserId, Cancellation));

        // More requests than the free failures of an address (NFR-10).
        for (var i = 0; i < FailureThrottle.FreeFailures + 2; i++)
        {
            using var refused = await client.GetAsync("/api/fields", Cancellation);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        // A wrong key from the same address is not yet slowed down: the disabled key was not counted as guessing.
        using var stranger = _factory.CreateClient(new TestDevice(Guid.Empty, Guid.Empty, Guid.Empty, "AgFieldHub-00000000-0000-4000-8000-000000000000"));
        using (var unknown = await stranger.GetAsync("/api/fields", Cancellation))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        }

        await AdministrationAsync(admin => admin.EnableAsync(device.UserId, Cancellation));
        using var accepted = await client.GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task The_last_active_admin_cannot_be_disabled_or_lose_the_role()
    {
        var first = await _factory.AddUserAsync();
        var second = await _factory.AddUserAsync();
        Assert.Equal(RoleChangeResult.Changed, await AdministrationAsync(admin => admin.SetAdminAsync(first.Id, true, Cancellation)));

        Assert.Equal(RoleChangeResult.LastAdmin, await AdministrationAsync(admin => admin.DisableAsync(first.Id, Cancellation)));
        Assert.Equal(RoleChangeResult.LastAdmin, await AdministrationAsync(admin => admin.SetAdminAsync(first.Id, false, Cancellation)));

        // A second admin, disabled, does not count; enabled, it does.
        await AdministrationAsync(admin => admin.SetAdminAsync(second.Id, true, Cancellation));
        await AdministrationAsync(admin => admin.DisableAsync(second.Id, Cancellation));
        Assert.Equal(RoleChangeResult.LastAdmin, await AdministrationAsync(admin => admin.SetAdminAsync(first.Id, false, Cancellation)));
        await AdministrationAsync(admin => admin.EnableAsync(second.Id, Cancellation));
        Assert.Equal(RoleChangeResult.Changed, await AdministrationAsync(admin => admin.SetAdminAsync(first.Id, false, Cancellation)));
        Assert.Equal(RoleChangeResult.Unchanged, await AdministrationAsync(admin => admin.SetAdminAsync(first.Id, false, Cancellation)));
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task The_session_tells_the_web_interface_whether_the_user_is_an_admin()
    {
        var admin = await _factory.AddUserAsync();
        var user = await _factory.AddUserAsync();
        await AdministrationAsync(administration => administration.SetAdminAsync(admin.Id, true, Cancellation));

        using var adminBrowser = await _factory.CreateLoggedInClientAsync(admin);
        using var userBrowser = await _factory.CreateLoggedInClientAsync(user);

        Assert.True((await adminBrowser.OpenAsync()).Account!.IsAdmin);
        Assert.False((await userBrowser.OpenAsync()).Account!.IsAdmin);
    }

    [Fact]
    public async Task Unknown_accounts_are_reported()
    {
        Assert.Equal(RoleChangeResult.NotFound, await AdministrationAsync(admin => admin.DisableAsync(Guid.NewGuid(), Cancellation)));
        Assert.Equal(RoleChangeResult.NotFound, await AdministrationAsync(admin => admin.SetAdminAsync(Guid.NewGuid(), true, Cancellation)));
        await using var scope = _factory.Services.CreateAsyncScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>().FindByEmailAsync("nobody@example.com"));
    }

    private async Task<RoleChangeResult> AdministrationAsync(Func<AccountAdministration, Task<RoleChangeResult>> change)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await change(scope.ServiceProvider.GetRequiredService<AccountAdministration>());
    }
}
