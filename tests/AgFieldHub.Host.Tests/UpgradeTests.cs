using System.Net;
using System.Text.Json;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// Installations of earlier versions start with this version and keep their data (OPS-05). Each release adds a backup of a
/// small installation to the folder Upgrades, made with <see cref="Create_the_fixture_of_this_version"/>. The fixture
/// "development" is of a state before the first release.
/// </summary>
[Requirement("OPS-05")]
public sealed class UpgradeTests
{
    private static readonly string FixtureFolder = Path.Combine(AppContext.BaseDirectory, "Upgrades");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string> Fixtures() =>
        [.. Directory.GetFiles(FixtureFolder, "*.zip").Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public async Task An_installation_of_an_earlier_version_starts_and_keeps_its_data(string fixture)
    {
        var details = JsonSerializer.Deserialize<FixtureDetails>(
            await File.ReadAllTextAsync(Path.Combine(FixtureFolder, fixture + ".json"), Cancellation), WebClient.Json)!;
        var dataFolder = Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N"));
        await RestoreAsync(Path.Combine(FixtureFolder, fixture + ".zip"), dataFolder);

        await using var server = new AgFieldHubFactory { DataFolderPath = dataFolder };

        // The device still connects with its key and sees its fields.
        using var device = server.CreateClient(new TestDevice(Guid.Empty, Guid.Empty, Guid.Empty, details.ApiKey));
        using var list = await device.GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(details.Fields, JsonElement.Parse(await list.Content.ReadAsStringAsync(Cancellation)).GetArrayLength());

        // The user logs in with the password, and the web interface shows the fields with their conflict and history.
        using var browser = server.CreateWebClient();
        using (var login = await browser.LoginAsync(details.Email, AgFieldHubFactory.Password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        // Accounts have a name since 0.10 (FRM-07): before anything else, the user of an earlier version is asked for it.
        if ((await browser.OpenAsync()).Account!.Name is null)
        {
            using var named = await browser.PutAsync("/app/api/account/name", new { name = "Anna Miller" });
            Assert.Equal(HttpStatusCode.OK, named.StatusCode);
        }

        var fields = await browser.GetJsonAsync<FieldDto[]>("~/fields");
        Assert.Equal(details.Fields, fields.Length);
        Assert.Equal(details.Conflicts, (await browser.GetJsonAsync<JsonElement>("~/conflicts")).GetArrayLength());
        foreach (var field in fields)
        {
            var detail = await browser.GetJsonAsync<JsonElement>($"~/fields/{field.Id}");
            Assert.NotEqual(0, detail.GetProperty("history").GetArrayLength());
        }

        // The stored states are those the history gives with this version.
        await using (var scope = server.Services.CreateAsyncScope())
        {
            var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);
            Assert.NotEqual(0, report.CheckedVersions);
            Assert.Empty(report.Differences);
        }

        // Everything else the installation holds can be read.
        Assert.Equal(details.Trashed, (await browser.GetJsonAsync<JsonElement>("~/trash")).GetArrayLength());
        foreach (var path in new[] { "/app/api/attention", "~/dashboard", "~/devices" })
        {
            using var response = await browser.GetAsync(path);
            Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode}");
        }

        if (details.Admin)
        {
            Assert.Equal(1, (await browser.GetJsonAsync<JsonElement>("/app/api/admin/invitations")).GetArrayLength());
            using var settings = await browser.GetAsync("/app/api/admin/settings");
            Assert.Contains("mail.example.com", await settings.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
            using var text = await browser.GetAsync("/app/api/site-texts/LegalNotice");
            Assert.Contains("A legal notice", await text.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        }

        if (details.Member is not null)
        {
            await CheckFarmsAsync(server, browser, details.Member);
        }

        // A field of the earlier version can still be changed.
        await AgShareUploads.FullUploadAsync(device, server.Clock, details.ExternalId, AgShareUploads.Field("Changed after upgrade", 130));
    }

    /// <summary>The farm with its name, member and invitation, and the member's other farms, one of which is to be deleted (since 0.10).</summary>
    private static async Task CheckFarmsAsync(AgFieldHubFactory server, WebClient owner, string memberEmail)
    {
        Assert.Equal("Miller Farm", Assert.Single(await owner.GetJsonAsync<FarmDto[]>("/app/api/farms")).Name);
        var members = await owner.GetJsonAsync<MemberDto[]>("~/members");
        Assert.Equal(2, members.Length);
        Assert.Equal(memberEmail, Assert.Single(members, member => member.Role == "Member").Email);
        Assert.Equal(1, (await owner.GetJsonAsync<JsonElement>("~/invitations")).GetProperty("invitations").GetArrayLength());

        using var member = server.CreateWebClient();
        using (var login = await member.LoginAsync(memberEmail, AgFieldHubFactory.Password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var farms = await member.GetJsonAsync<FarmDto[]>("/app/api/farms");
        Assert.Equal(["Member", "Owner", "Owner"], farms.Select(farm => farm.Role).Order(StringComparer.Ordinal));
        Assert.Equal("Old farm", Assert.Single(farms, farm => farm.Deletion is not null).Name);
    }

    /// <summary>
    /// Writes a backup of a small installation, and what the upgrade test needs to know about it, into the source folder
    /// Upgrades. Run it once per release, with the version in the environment variable UPGRADE_FIXTURE, for example 0.9.0, and
    /// commit both files. Existing fixtures are not replaced: they are what earlier versions wrote.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task Create_the_fixture_of_this_version()
    {
        var version = Environment.GetEnvironmentVariable("UPGRADE_FIXTURE");
        Assert.False(string.IsNullOrWhiteSpace(version), "Set UPGRADE_FIXTURE to the version, for example 0.9.0.");
        var target = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Upgrades"));
        var name = Path.Combine(target, version);
        Assert.False(File.Exists(name + ".zip"), $"The fixture {version} exists already.");

        await using var server = new AgFieldHubFactory();
        var user = await server.AddUserAsync();
        var first = await server.AddDeviceAsync(user.Id, "Tractor");
        using var firstClient = server.CreateClient(first);
        using var second = server.CreateClient(await server.AddDeviceAsync(user.Id, "Second tractor"));

        // A field with history and a conflict, and a second field with a guidance line.
        var externalId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(firstClient, server.Clock, externalId, AgShareUploads.Field("North", 100, lines: ("AB 1", 10)));
        server.Clock.Advance(TimeSpan.FromHours(1));
        (await second.GetAsync("/api/fields", Cancellation)).Dispose();
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        server.Clock.Advance(TimeSpan.FromSeconds(5));
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        server.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(firstClient, server.Clock, externalId, AgShareUploads.Field("North", 120, lines: ("AB 1", 20)));
        server.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.PatchBoundaryAsync(second, externalId, AgShareUploads.Field("North", 150, lines: ("AB 1", 10)));
        await AgShareUploads.FullUploadAsync(firstClient, server.Clock, Guid.NewGuid(), AgShareUploads.Field("South", 80, east: 5_000, lines: ("Headland", 30)));

        await AddOtherRecordsAsync(server, user, firstClient, second);
        using (var browser = await server.CreateLoggedInClientAsync(user))
        {
            var file = TestShapefile.Create(new TestShapefile.Row("Miller", "1", new TestShapefile.Square(20_000, 100)));
            await SendAsync(browser.PostAsync("~/import", WebApi.ImportTests.Form(file, """[{"row":1,"part":1,"name":"Imported"}]""")));
        }

        var member = await AddFarmRecordsAsync(server, user);

        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, await new ManagementCommands(server.Services, output, error).InvokeAsync(["backup", "--to", target]));
        var backup = output.ToString().Trim()["Created the backup: ".Length..];
        File.Move(backup, name + ".zip");
        var details = new FixtureDetails(user.Email, first.ApiKey, externalId, Fields: 4, Conflicts: 1, Trashed: 1, Admin: true, Member: member.Email);
        await File.WriteAllTextAsync(name + ".json", JsonSerializer.Serialize(details, BackupJson) + "\n", Cancellation);
    }

    /// <summary>
    /// One of every other kind of record: a field with a resolved conflict, a restored version, a notice and an attention
    /// entry, a field in the trash, a dismissed duplicate, settings, a site text and an invitation.
    /// </summary>
    private static async Task AddOtherRecordsAsync(AgFieldHubFactory server, TestUser user, HttpClient first, HttpClient second)
    {
        await using (var scope = server.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(user.Id, true, Cancellation);
        }

        using var browser = await server.CreateLoggedInClientAsync(user);
        var externalId = Guid.NewGuid();
        static string Field(double side, double line) => AgShareUploads.Field("East", side, east: 10_000, lines: ("AB 1", line));
        await AgShareUploads.FullUploadAsync(first, server.Clock, externalId, Field(100, 10));
        server.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.PatchBoundaryAsync(second, externalId, Field(120, 10));
        var id = (await browser.GetJsonAsync<NamedDto[]>("~/fields")).Single(field => field.Name == "East").Id;

        var current = (await browser.GetJsonAsync<JsonElement>($"~/fields/{id}")).GetProperty("currentVersionId").GetGuid();
        var conflict = (await browser.GetJsonAsync<JsonElement>($"~/fields/{id}/conflicts"))[0];
        var choices = conflict.GetProperty("parts").EnumerateArray()
            .Select(part => new { part = part.GetProperty("part").GetString(), choice = "Other" });
        await SendAsync(browser.PostAsync(
            $"~/fields/{id}/conflicts/{conflict.GetProperty("id").GetGuid()}/resolve",
            new { currentVersionId = current, choices }));

        // The second device replaces a change of the first one that it may have known: a notice. The first device then sends its
        // unchanged field: an attention entry.
        server.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, server.Clock, externalId, Field(140, 20));
        server.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(second, server.Clock, externalId, Field(150, 20));
        server.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, server.Clock, externalId, Field(140, 20));
        var entries = (await browser.GetJsonAsync<JsonElement>($"~/fields/{id}/entries")).GetProperty("entries")
            .EnumerateArray().Select(entry => entry.GetProperty("kind").GetString()).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(["Attention", "Notice"], entries);

        // A field with a deleted guidance line and a restored version, marked as different from another, in the trash.
        var westId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, server.Clock, westId, AgShareUploads.Field("West", 90, east: 20_000, lines: ("AB 1", 10)));
        await AgShareUploads.DeleteLineAsync(first, westId, "AB 1");
        var south = (await browser.GetJsonAsync<NamedDto[]>("~/fields")).Single(field => field.Name == "South").Id;
        var west = (await browser.GetJsonAsync<NamedDto[]>("~/fields")).Single(field => field.Name == "West").Id;
        var firstVersion = (await browser.GetJsonAsync<JsonElement>($"~/fields/{west}")).GetProperty("history").EnumerateArray()
            .SelectMany(group => group.GetProperty("versions").EnumerateArray())
            .Single(version => version.GetProperty("number").GetInt32() == 1).GetProperty("id").GetGuid();
        await SendAsync(browser.PostAsync($"~/fields/{west}/versions/{firstVersion}/restore", null));
        await SendAsync(browser.PostAsync($"~/fields/{south}/duplicates/{west}/dismiss", null));
        await SendAsync(browser.PostAsync($"~/fields/{west}/trash", null));

        await SendAsync(browser.PutAsync("/app/api/admin/settings/server-language", new { language = "de" }));
        await SendAsync(browser.PutAsync(
            "/app/api/admin/settings/email", new { host = "mail.example.com", port = 587, security = "StartTls", senderAddress = "hub@example.com" }));
        await SendAsync(browser.PatchAsync("/app/api/admin/site-texts/LegalNotice", new { texts = new { en = "A legal notice" } }));
        await SendAsync(browser.PostAsync("/app/api/admin/invitations", new { email = "invited@example.com", send = false }));
    }

    /// <summary>A name, a member and an invitation for the farm, and another farm of the member that is to be deleted.</summary>
    private static async Task<TestUser> AddFarmRecordsAsync(AgFieldHubFactory server, TestUser user)
    {
        var farmId = await server.FarmOfAsync(user.Id);
        var member = await server.AddUserAsync("Ben Miller");
        await server.AddMemberAsync(farmId, member.Id);
        using var owner = await server.CreateLoggedInClientAsync(user);
        await SendAsync(owner.PutAsync($"/app/api/farms/{farmId}/name", new { name = "Miller Farm" }));
        await SendAsync(owner.PostAsync($"/app/api/farms/{farmId}/invitations?send=false", new { email = "jan@example.com", role = "Owner" }));

        Guid old;
        await using (var scope = server.Services.CreateAsyncScope())
        {
            old = (await scope.ServiceProvider.GetRequiredService<FarmOperations>().CreateAsync(member.Id, "Old farm", Cancellation))!.Id;
        }

        using var browser = await server.CreateLoggedInClientAsync(member);
        await SendAsync(browser.PostAsync($"/app/api/farms/{old}/deletion", null));
        return member;
    }

    private static async Task SendAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage?.RequestUri}: {response.StatusCode} {await response.Content.ReadAsStringAsync(Cancellation)}");
    }

    private static readonly JsonSerializerOptions BackupJson = new(WebClient.Json) { WriteIndented = true };

    private static async Task RestoreAsync(string backup, string dataFolder)
    {
        await using var services = new ServiceCollection()
            .AddSingleton(new DataFolder(dataFolder))
            .AddSingleton(TimeProvider.System)
            .AddAgFieldHubStorage()
            .BuildServiceProvider();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await new ManagementCommands(services, output, error).InvokeAsync(["restore", backup]);
        SqliteConnection.ClearAllPools();
        Assert.True(exitCode == 0, error.ToString());
    }

    /// <summary>What the upgrade test knows about a fixture. The user's password is <see cref="AgFieldHubFactory.Password"/>.</summary>
    private sealed record FixtureDetails(string Email, string ApiKey, Guid ExternalId, int Fields, int Conflicts, int Trashed = 0, bool Admin = false, string? Member = null);

    private sealed record FarmDto(string? Name, string Role, JsonElement? Deletion);

    private sealed record MemberDto(string Email, string Role);

    private sealed record FieldDto(Guid Id);

    private sealed record NamedDto(Guid Id, string Name);
}
