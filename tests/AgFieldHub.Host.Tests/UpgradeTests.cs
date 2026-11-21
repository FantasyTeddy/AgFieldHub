using System.Net;
using System.Text.Json;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// Installations of earlier versions start with this version and keep their data (OPS-05). Each release adds a backup of a
/// small installation to the folder Upgrades, made with <see cref="Create_the_fixture_of_this_version"/>; until 1.0 there is
/// one fixture of the development state.
/// </summary>
[Requirement("OPS-05")]
public sealed class UpgradeTests
{
    private static readonly string FixtureFolder = Path.Combine(AppContext.BaseDirectory, "Upgrades");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string> Fixtures() =>
        [.. Directory.GetFiles(FixtureFolder, "*.zip").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)!];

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
        using var device = server.CreateClient(new TestDevice(Guid.Empty, Guid.Empty, details.ApiKey));
        using var list = await device.GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(details.Fields, JsonDocument.Parse(await list.Content.ReadAsStringAsync(Cancellation)).RootElement.GetArrayLength());

        // The user logs in with the password, and the web interface shows the fields with their conflict and history.
        using var browser = server.CreateWebClient();
        using (var login = await browser.LoginAsync(details.Email, AgFieldHubFactory.Password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var fields = await browser.GetJsonAsync<FieldDto[]>("/app/api/fields");
        Assert.Equal(details.Fields, fields.Length);
        Assert.Equal(details.Conflicts, (await browser.GetJsonAsync<JsonElement>("/app/api/conflicts")).GetArrayLength());
        foreach (var field in fields)
        {
            var detail = await browser.GetJsonAsync<JsonElement>($"/app/api/fields/{field.Id}");
            Assert.NotEqual(0, detail.GetProperty("history").GetArrayLength());
        }

        // A field of the earlier version can still be changed.
        await AgShareUploads.FullUploadAsync(device, server.Clock, details.ExternalId, AgShareUploads.Field("Changed after upgrade", 130));
    }

    /// <summary>
    /// Writes a backup of a small installation, and what the upgrade test needs to know about it, into the source folder
    /// Upgrades. Run it once per release, name the files after the release, and commit them.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task Create_the_fixture_of_this_version()
    {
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

        var target = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Upgrades"));
        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, await new ManagementCommands(server.Services, output, error).InvokeAsync(["backup", "--to", target]));
        var backup = output.ToString().Trim()["Created the backup: ".Length..];
        var name = Path.Combine(target, "development");
        File.Move(backup, name + ".zip", overwrite: true);
        var details = new FixtureDetails(user.Email, first.ApiKey, externalId, Fields: 2, Conflicts: 1);
        await File.WriteAllTextAsync(name + ".json", JsonSerializer.Serialize(details, BackupJson) + "\n", Cancellation);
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
    private sealed record FixtureDetails(string Email, string ApiKey, Guid ExternalId, int Fields, int Conflicts);

    private sealed record FieldDto(Guid Id);
}
