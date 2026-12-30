using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Every account has the name of its person, and the members of a farm see it (FRM-07).</summary>
[Requirement("FRM-07")]
public sealed partial class NameTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private const string Password = "the password of a new farmer";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("set-up", null)]
    [InlineData("set-up", " ")]
    [InlineData("sign-up", null)]
    [InlineData("sign-up", " ")]
    [InlineData("invitation", null)]
    [InlineData("invitation", " ")]
    public async Task No_account_is_created_in_the_web_interface_without_a_name(string way, string? name)
    {
        await using var server = new AgFieldHubFactory();
        using var visitor = server.CreateWebClient();
        await visitor.OpenAsync();
        await using var scope = server.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AgFieldHubDbContext>();
        var before = 0;
        var token = "";
        if (way == "invitation")
        {
            var admin = await server.AddUserAsync();
            token = (await services.GetRequiredService<Invitations>().InviteAsync("ann@example.com", admin.Id, Cancellation)).Token;
            before = 1;
        }
        else if (way == "sign-up")
        {
            var settings = await services.GetRequiredService<ISettingsStore>().GetAsync(Cancellation);
            settings.RegistrationOpen = true;
            await services.GetRequiredService<ISettingsStore>().SaveAsync(settings, Cancellation);
        }

        async Task<HttpResponseMessage> CreateAsync(string? entered) => way switch
        {
            "set-up" => await visitor.PostAsync("/app/api/setup", new
            {
                name = entered,
                email = "ann@example.com",
                password = Password,
                code = (await File.ReadAllTextAsync(Path.Combine(server.DataFolderPath, "setup-code.txt"), Cancellation)).Trim(),
            }),
            "sign-up" => await visitor.PostAsync("/app/api/registration", new { name = entered, email = "ann@example.com", password = Password }),
            _ => await visitor.PostAsync("/app/api/invitation/accept", new { token, name = entered, password = Password }),
        };

        using (var refused = await CreateAsync(name))
        {
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "InvalidName");
        }

        Assert.Equal(before, await db.Users.CountAsync(Cancellation));

        // The refusal used up neither the code nor the invitation.
        using var created = await CreateAsync("  Ann Newcomer ");
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal("Ann Newcomer", (await visitor.OpenAsync()).Account?.Name);
    }

    /// <summary>An empty form names its first problem rather than saying that something is missing.</summary>
    [Theory]
    [InlineData("/app/api/setup")]
    [InlineData("/app/api/registration")]
    public async Task An_empty_form_says_that_the_name_is_missing(string path)
    {
        using var visitor = factory.CreateWebClient();
        await visitor.OpenAsync();

        using var response = await visitor.PostAsync(path, new { name = "", email = "", password = "", code = "" });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InvalidName");
    }

    /// <summary>Goes through every address of the web API, so that a new one without the check fails.</summary>
    [Fact]
    public async Task An_account_without_a_name_can_only_enter_it()
    {
        var user = await factory.AddUserAsync(name: null);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            // An admin, as others are refused in the administration anyway.
            await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Users.Where(candidate => candidate.Id == user.Id)
                .ExecuteUpdateAsync(admin => admin.SetProperty(u => u.IsAdmin, true), Cancellation);
        }

        using var browser = await factory.CreateLoggedInClientAsync(user);
        var asked = 0;
        foreach (var endpoint in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            if (!path.StartsWith("/app/api/", StringComparison.Ordinal)
                || endpoint.Metadata.GetMetadata<IAuthorizeData>() is null
                || path is "/app/api/account/name" or "/app/api/session")
            {
                continue;
            }

            var method = new HttpMethod(endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods[0]);
            var address = Parameter().Replace(path, match => match.Value switch
            {
                var value when value.Contains("guid", StringComparison.Ordinal) => $"{Guid.NewGuid()}",
                "{kind}" when path.Contains("/entries/", StringComparison.Ordinal) => "Notice",
                _ => "Welcome",
            });
            using var response = await browser.SendAsync(method, address, method == HttpMethod.Get ? null : new { });
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {address}: {response.StatusCode}");
            await AssertProblemAsync(response, HttpStatusCode.Forbidden, "NameRequired");
            asked++;
        }

        Assert.True(asked > 40, $"Only {asked} addresses were tried.");
    }

    [Fact]
    public async Task A_person_is_asked_once_and_the_devices_work_before()
    {
        var user = await factory.AddUserAsync(name: null);
        var device = await factory.AddDeviceAsync(user.Id, "Tractor");
        using var tractor = factory.CreateClient(device);
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North"));

        using var browser = await factory.CreateLoggedInClientAsync(user);
        Assert.Null((await browser.OpenAsync()).Account!.Name);
        using (var refused = await browser.PutAsync("/app/api/account/name", new { name = " " }))
        {
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "InvalidName");
        }

        using (var saved = await browser.PutAsync("/app/api/account/name", new { name = "Anna Miller" }))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        Assert.Equal(1, (await browser.GetJsonAsync<JsonElement>("/app/api/fields")).GetArrayLength());

        // Another login is not asked again.
        using var other = await factory.CreateLoggedInClientAsync(user);
        Assert.Equal("Anna Miller", (await other.OpenAsync()).Account!.Name);
    }

    /// <summary>For example two open tabs, or a login on another device at the same moment.</summary>
    [Fact]
    public async Task A_name_is_saved_while_the_account_changes_in_other_ways()
    {
        var user = await factory.AddUserAsync(name: null);
        using var browser = await factory.CreateLoggedInClientAsync(user);
        for (var round = 0; round < 10; round++)
        {
            var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
                browser.PutAsync("/app/api/account/name", new { name = $"Anna {i}" })));
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        }
    }

    [Fact]
    public async Task Accounts_from_the_command_and_the_configuration_have_no_name_yet()
    {
        await using var server = new AgFieldHubFactory
        {
            Settings = new() { ["AgFieldHub:Admin:Email"] = "admin@example.com", ["AgFieldHub:Admin:Password"] = Password },
        };
        using var output = new StringWriter();
        Assert.Equal(0, await new ManagementCommands(server.Services, output, output).InvokeAsync(["user", "add", "ben@example.com"]));

        await using var scope = server.Services.CreateAsyncScope();
        Assert.Equal([null, null], await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Users.Select(user => user.Name).ToListAsync(Cancellation));
    }

    /// <summary>The name, the email address until there is one, and nobody once the account is deleted (FRM-05).</summary>
    [Fact]
    [Requirement("FRM-05")]
    public async Task The_members_of_a_farm_see_who_restored_a_version_or_deleted_a_field()
    {
        var owner = await factory.AddUserAsync("Thomas Miller");
        var member = await factory.AddUserAsync("Anna Miller");
        var device = await factory.AddDeviceAsync(owner.Id, "Tractor");
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var own = await factory.FarmOfAsync(member.Id);
        await factory.AddMemberAsync(device.FarmId, member.Id);
        await db.Farms.Where(farm => farm.Id == own).ExecuteDeleteAsync(Cancellation);
        using var tractor = factory.CreateClient(device);
        var external = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, external, AgShareUploads.Field("North"));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, external, AgShareUploads.Field("North", side: 120));

        using var ownerBrowser = await factory.CreateLoggedInClientAsync(owner);
        using var memberBrowser = await factory.CreateLoggedInClientAsync(member);
        var id = (await memberBrowser.GetJsonAsync<JsonElement>("/app/api/fields"))[0].GetProperty("id").GetGuid();
        var first = Versions(await memberBrowser.GetJsonAsync<JsonElement>($"/app/api/fields/{id}")).Last().GetProperty("id").GetGuid();
        (await memberBrowser.PostAsync($"/app/api/fields/{id}/versions/{first}/restore", null)).EnsureSuccessStatusCode().Dispose();

        async Task<(string? Name, bool IsYou)[]> SeenAsync(WebClient browser)
        {
            var newest = Versions(await browser.GetJsonAsync<JsonElement>($"/app/api/fields/{id}"))
                .First(version => version.GetProperty("kind").GetString() == "Restore");
            var activity = (await browser.GetJsonAsync<JsonElement>("/app/api/dashboard")).GetProperty("activity").EnumerateArray()
                .First(entry => entry.GetProperty("kind").GetString() == "VersionRestored");
            return [Person(newest), Person(activity)];
        }

        Assert.All(await SeenAsync(ownerBrowser), person => Assert.Equal(("Anna Miller", false), person));
        Assert.All(await SeenAsync(memberBrowser), person => Assert.Equal(("Anna Miller", true), person));
        var uploaded = Versions(await ownerBrowser.GetJsonAsync<JsonElement>($"/app/api/fields/{id}")).Last();
        Assert.Equal(JsonValueKind.Null, uploaded.GetProperty("person").ValueKind);

        // The deletion is in the activity, and in the history once the tractor uploads the field again.
        (await memberBrowser.PostAsync($"/app/api/fields/{id}/trash", null)).EnsureSuccessStatusCode().Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, external, AgShareUploads.Field("North", side: 140));
        var deleted = (await ownerBrowser.GetJsonAsync<JsonElement>("/app/api/dashboard")).GetProperty("activity").EnumerateArray()
            .First(entry => entry.GetProperty("kind").GetString() == "Deletion");
        Assert.Equal(("Anna Miller", false), Person(deleted));
        var broughtBack = Versions(await ownerBrowser.GetJsonAsync<JsonElement>($"/app/api/fields/{id}")).First();
        Assert.Equal(("Anna Miller", false), Person(broughtBack.GetProperty("restoredFromTrash")));

        await db.Users.Where(user => user.Id == member.Id).ExecuteUpdateAsync(user => user.SetProperty(u => u.Name, (string?)null), Cancellation);
        Assert.All(await SeenAsync(ownerBrowser), person => Assert.Equal((member.Email, false), person));

        await scope.ServiceProvider.GetRequiredService<IAccountStore>().DeleteAccountAsync(member.Id, Cancellation);
        Assert.All(await SeenAsync(ownerBrowser), person => Assert.Equal((null, false), person));
    }

    /// <summary>SQLite compares only ASCII letters regardless of case.</summary>
    [Theory]
    [InlineData("jörg")]
    [InlineData("MÜLLER")]
    [InlineData("@example.com")]
    public async Task Admins_find_accounts_by_name_or_address(string search)
    {
        await using var server = new AgFieldHubFactory
        {
            Settings = new() { ["AgFieldHub:Admin:Email"] = "admin@example.com", ["AgFieldHub:Admin:Password"] = AgFieldHubFactory.Password },
        };
        _ = server.Services;
        using var admin = server.CreateWebClient();
        (await admin.LoginAsync("admin@example.com", AgFieldHubFactory.Password)).Dispose();
        (await admin.PutAsync("/app/api/account/name", new { name = "Admin" })).Dispose();
        var user = await server.AddUserAsync("Jörg Müller");

        var found = await admin.GetJsonAsync<JsonElement>($"/app/api/admin/users?search={Uri.EscapeDataString(search)}");

        var entry = Assert.Single(found.GetProperty("users").EnumerateArray(), candidate => candidate.GetProperty("id").GetGuid() == user.Id);
        Assert.Equal("Jörg Müller", entry.GetProperty("name").GetString());
        Assert.Equal(search == "@example.com" ? 2 : 1, found.GetProperty("total").GetInt32());
    }

    private static IEnumerable<JsonElement> Versions(JsonElement detail) =>
        detail.GetProperty("history").EnumerateArray().SelectMany(group => group.GetProperty("versions").EnumerateArray());

    private static (string? Name, bool IsYou) Person(JsonElement entry) =>
        (entry.GetProperty("person").GetProperty("name").GetString(), entry.GetProperty("person").GetProperty("isYou").GetBoolean());

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, JsonElement.Parse(await response.Content.ReadAsStringAsync(Cancellation)).GetProperty("code").GetString());
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parameter();
}
