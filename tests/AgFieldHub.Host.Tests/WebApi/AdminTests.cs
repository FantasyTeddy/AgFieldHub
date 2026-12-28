using System.Net;
using System.Text.Json;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The admin area's accounts: listing, disabling, the admin role and password reset links (ACC-03, ACC-05, ACC-07).</summary>
[Requirement("ACC-07")]
public sealed class AdminTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    [Requirement("ACC-03")]
    public async Task Only_admins_reach_the_admin_area()
    {
        var user = await _factory.AddUserAsync();
        using var anonymous = _factory.CreateWebClient();
        using var userBrowser = await _factory.CreateLoggedInClientAsync(user);
        var (_, adminBrowser) = await AdminAsync();

        using (var response = await anonymous.GetAsync("/app/api/admin/users"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using (var response = await userBrowser.GetAsync("/app/api/admin/users"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var response = await userBrowser.PutAsync($"/app/api/admin/users/{user.Id}/admin", new { isAdmin = true }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var response = await adminBrowser.GetAsync("/app/api/admin/users"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        adminBrowser.Dispose();
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task The_list_shows_the_number_of_devices_and_fields_but_nothing_of_the_fields_themselves()
    {
        var device = await _factory.AddUserWithDeviceAsync();
        using var client = _factory.CreateClient(device);
        await AgShareUploads.FullUploadAsync(client, _factory.Clock, Guid.NewGuid(), AgShareUploads.Field("Secret field", 100));

        // A field in the trash is not counted.
        var trashed = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(client, _factory.Clock, trashed, AgShareUploads.Field("Old field", 80, east: 5_000));
        (await client.DeleteAsync($"/api/fields/{trashed}", Cancellation)).Dispose();
        var (admin, browser) = await AdminAsync();
        using var _ = browser;

        using var response = await browser.GetAsync("/app/api/admin/users");
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        var users = JsonSerializer.Deserialize<AdminUserPageDto>(text, WebClient.Json)!.Users;

        Assert.DoesNotContain("Secret field", text, StringComparison.Ordinal);
        var owner = Assert.Single(users, user => user.Id == device.UserId);
        Assert.Equal(1, owner.Devices);
        Assert.Equal(1, owner.Fields);
        Assert.False(owner.IsAdmin);
        Assert.False(owner.IsYou);
        Assert.True(Assert.Single(users, user => user.Id == admin.Id).IsYou);
        Assert.InRange(owner.CreatedAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task The_list_comes_in_pages_of_25_newest_first_and_can_be_searched()
    {
        var (_, browser) = await AdminAsync();
        using var _ = browser;
        var created = new List<TestUser>();
        for (var i = 0; i < 30; i++)
        {
            created.Add(await _factory.AddUserAsync());
        }

        var first = await browser.GetJsonAsync<AdminUserPageDto>("/app/api/admin/users");
        var second = await browser.GetJsonAsync<AdminUserPageDto>("/app/api/admin/users?page=2");

        Assert.Equal(31, first.Total);
        Assert.Equal(25, first.Users.Length);
        Assert.Equal(6, second.Users.Length);
        Assert.Equal(created[^1].Id, first.Users[0].Id);
        Assert.Empty(first.Users.Select(user => user.Id).Intersect(second.Users.Select(user => user.Id)));

        // Part of an address, in any letter case.
        var wanted = created[17].Email;
        var found = await browser.GetJsonAsync<AdminUserPageDto>($"/app/api/admin/users?search={Uri.EscapeDataString(wanted[..12].ToUpperInvariant())}");
        Assert.Equal(1, found.Total);
        Assert.Equal(wanted, Assert.Single(found.Users).Email);
    }

    [Fact]
    public async Task One_account_is_as_in_the_list_and_only_for_admins()
    {
        var device = await _factory.AddUserWithDeviceAsync();
        var user = await _factory.AddUserAsync();
        using var userBrowser = await _factory.CreateLoggedInClientAsync(user);
        var (admin, browser) = await AdminAsync();
        using var _ = browser;

        var listed = Assert.Single(await UsersAsync(browser), one => one.Id == device.UserId);
        Assert.Equal(listed, await browser.GetJsonAsync<AdminUserDto>($"/app/api/admin/users/{device.UserId}"));
        Assert.Equal(1, listed.Devices);
        Assert.True((await browser.GetJsonAsync<AdminUserDto>($"/app/api/admin/users/{admin.Id}")).IsYou);

        using (var response = await browser.GetAsync($"/app/api/admin/users/{Guid.NewGuid()}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using (var response = await userBrowser.GetAsync($"/app/api/admin/users/{user.Id}"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Disabling_and_enabling_an_account()
    {
        var user = await _factory.AddUserAsync();
        using var userBrowser = await _factory.CreateLoggedInClientAsync(user);
        var (_, browser) = await AdminAsync();
        using var _ = browser;

        using (var response = await browser.PutAsync($"/app/api/admin/users/{user.Id}/disabled", new { disabled = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Null((await userBrowser.OpenAsync()).Account);
        Assert.NotNull(Assert.Single(await UsersAsync(browser), listed => listed.Id == user.Id).DisabledAt);

        using (var response = await browser.PutAsync($"/app/api/admin/users/{user.Id}/disabled", new { disabled = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Null(Assert.Single(await UsersAsync(browser), listed => listed.Id == user.Id).DisabledAt);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task A_role_taken_away_counts_at_once_and_admins_cannot_change_their_own_account()
    {
        var other = await _factory.AddUserAsync();
        var (admin, browser) = await AdminAsync();
        using var _ = browser;
        using (var response = await browser.PutAsync($"/app/api/admin/users/{other.Id}/admin", new { isAdmin = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using var otherBrowser = await _factory.CreateLoggedInClientAsync(other);
        using (var response = await otherBrowser.GetAsync("/app/api/admin/users"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await browser.PutAsync($"/app/api/admin/users/{other.Id}/admin", new { isAdmin = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using (var response = await otherBrowser.GetAsync("/app/api/admin/users"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        foreach (var (path, body) in new (string, object)[] { ("disabled", new { disabled = true }), ("admin", new { isAdmin = false }) })
        {
            using var own = await browser.PutAsync($"/app/api/admin/users/{admin.Id}/{path}", body);
            Assert.Equal(HttpStatusCode.BadRequest, own.StatusCode);
            Assert.Equal("OwnAccount", (await own.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }
    }

    [Fact]
    [Requirement("ACC-05")]
    public async Task A_password_reset_link_sets_a_new_password_once_and_ends_the_other_sessions()
    {
        var user = await _factory.AddUserAsync();
        using var oldSession = await _factory.CreateLoggedInClientAsync(user);
        var (_, browser) = await AdminAsync();
        using var _ = browser;

        var link = await ResetLinkAsync(browser, user.Id);
        // The token follows "#", which browsers do not send to a server: no log of a reverse proxy holds it.
        Assert.StartsWith($"http://localhost/reset-password#user={user.Id}&token=", link.Link, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromHours(24), link.ExpiresAt - _factory.Clock.GetUtcNow());

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using (var reset = await visitor.PostAsync("/app/api/password-reset", Request(link, "a new and uncommon password")))
        {
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        }

        Assert.Equal(user.Email, (await visitor.OpenAsync()).Account!.Email);
        Assert.Null((await oldSession.OpenAsync()).Account);
        using (var oldPassword = _factory.CreateWebClient())
        using (var login = await oldPassword.LoginAsync(user.Email, AgFieldHubFactory.Password))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        }

        // Used once: the password has changed since the link was made.
        using var again = _factory.CreateWebClient();
        await again.OpenAsync();
        using var second = await again.PostAsync("/app/api/password-reset", Request(link, "yet another uncommon password"));
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal("InvalidLink", (await second.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    /// <summary>A new link replaces the earlier one, as for invitations (review of M4 part 2).</summary>
    [Fact]
    [Requirement("ACC-05")]
    public async Task A_new_reset_link_ends_the_earlier_one()
    {
        var user = await _factory.AddUserAsync();
        var (_, browser) = await AdminAsync();
        using var _ = browser;
        var earlier = await ResetLinkAsync(browser, user.Id);
        var later = await ResetLinkAsync(browser, user.Id);

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using (var old = await visitor.PostAsync("/app/api/password-reset", Request(earlier, "a new and uncommon password")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode);
            Assert.Equal("InvalidLink", (await old.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }

        using var current = await visitor.PostAsync("/app/api/password-reset", Request(later, "a new and uncommon password"));
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
    }

    [Theory]
    [Requirement("ACC-05")]
    [InlineData("short", "PasswordTooShort")]
    [InlineData("tampered", "InvalidLink")]
    [InlineData("disabled", "AccountDisabled")]
    public async Task A_password_reset_is_refused_without_changing_anything(string case_, string code)
    {
        var user = await _factory.AddUserAsync();
        var (_, browser) = await AdminAsync();
        using var _ = browser;
        var link = await ResetLinkAsync(browser, user.Id);
        if (case_ == "disabled")
        {
            (await browser.PutAsync($"/app/api/admin/users/{user.Id}/disabled", new { disabled = true })).Dispose();
        }

        var request = case_ switch
        {
            "short" => Request(link, "too short"),
            "tampered" => Request(link with { Link = link.Link[..^4] + "AAAA" }, "a new and uncommon password"),
            _ => Request(link, "a new and uncommon password"),
        };
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using var response = await visitor.PostAsync("/app/api/password-reset", request);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHub.Storage.AgFieldHubUser>>();
        Assert.True(await users.CheckPasswordAsync((await users.FindByIdAsync(user.Id.ToString()))!, AgFieldHubFactory.Password));
    }

    [Fact]
    [Requirement("ACC-05")]
    public void Reset_links_are_valid_for_24_hours()
    {
        var options = _factory.Services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value;

        Assert.Equal(TimeSpan.FromHours(24), options.TokenLifespan);
    }

    /// <summary>An admin, created as on the first start, with a browser in which the admin is logged in.</summary>
    private async Task<(TestUser Admin, WebClient Browser)> AdminAsync()
    {
        var admin = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        return (admin, await _factory.CreateLoggedInClientAsync(admin));
    }

    private static async Task<AdminUserDto[]> UsersAsync(WebClient browser) =>
        (await browser.GetJsonAsync<AdminUserPageDto>("/app/api/admin/users")).Users;

    private static async Task<LinkDto> ResetLinkAsync(WebClient browser, Guid userId)
    {
        using var response = await browser.PostAsync($"/app/api/admin/users/{userId}/password-reset-link", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LinkDto>(WebClient.Json, Cancellation))!;
    }

    /// <summary>The request the reset page sends: the account and the token from the link, and the new password.</summary>
    private static object Request(LinkDto link, string password)
    {
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(link.Link).Fragment.TrimStart('#'));
        return new { userId = Guid.Parse(query["user"]!), token = query["token"], password };
    }

    private sealed record AdminUserDto(Guid Id, string Email, bool IsAdmin, DateTimeOffset? DisabledAt, DateTimeOffset CreatedAt, int Devices, int Fields, bool IsYou);

    private sealed record LinkDto(string Link, DateTimeOffset ExpiresAt);

    private sealed record AdminUserPageDto(AdminUserDto[] Users, int Page, int PageSize, int Total);
}
