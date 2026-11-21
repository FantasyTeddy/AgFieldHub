using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>Backups by command and restoring them into an empty installation (OPS-03, OPS-04, NFR-01).</summary>
public sealed class BackupTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _source = new();

    private readonly string _temporary = Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _source.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_temporary, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    [Fact]
    [Requirement("NFR-01")]
    [Requirement("OPS-03")]
    [Requirement("OPS-04")]
    public async Task A_backup_made_while_the_server_runs_restores_into_an_empty_installation_with_all_data_identical()
    {
        var device = await FieldWithConflictAsync();
        var backup = await BackupAsync();
        await _source.DisposeServerAsync();

        var target = Path.Combine(_temporary, "restored");
        var (exitCode, output, error) = await RunAsync(target, "restore", backup);

        Assert.True(exitCode == 0, error);
        Assert.Contains("Restored the backup", output, StringComparison.Ordinal);
        Assert.Equal(await ReadDatabaseAsync(_source.DataFolderPath), await ReadDatabaseAsync(target));
        Assert.Equal(ReadFiles(Path.Combine(_source.DataFolderPath, "originals")), ReadFiles(Path.Combine(target, "originals")));
        Assert.NotEmpty(ReadFiles(Path.Combine(target, "originals")));
        Assert.Equal(ReadFiles(Path.Combine(_source.DataFolderPath, "keys")), ReadFiles(Path.Combine(target, "keys")));

        // The restored installation runs: the device's key works and the field still has its conflict.
        await using var restored = new AgFieldHubFactory { DataFolderPath = target };
        using var client = restored.CreateClient(device);
        using var response = await client.GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var scope = restored.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Assert.Equal(1, db.Conflicts.Count());
    }

    [Fact]
    [Requirement("OPS-03")]
    public async Task A_backup_contains_the_database_originals_keys_and_a_description_but_not_other_backups()
    {
        await FieldWithConflictAsync();
        var first = await BackupAsync(intoBackupFolder: true);
        var second = await BackupAsync(intoBackupFolder: true);

        Assert.Equal(Path.Combine(_source.DataFolderPath, "backups"), Path.GetDirectoryName(second));
        Assert.Matches(@"^agfieldhub-backup-\d{8}T\d{6}Z(-\d+)?\.zip$", Path.GetFileName(second));
        Assert.NotEqual(first, second);
        await using var zip = await ZipFile.OpenReadAsync(second, Cancellation);
        var names = zip.Entries.Select(entry => entry.FullName).ToList();
        Assert.Contains("agfieldhub.db", names);
        Assert.Contains("backup.json", names);
        Assert.Contains(names, name => name.StartsWith("originals/", StringComparison.Ordinal));
        Assert.Contains(names, name => name.StartsWith("keys/", StringComparison.Ordinal));
        Assert.DoesNotContain(names, name => name.Contains("backup-", StringComparison.Ordinal) || name.EndsWith(".lock", StringComparison.Ordinal));

        await using var description = await zip.GetEntry("backup.json")!.OpenAsync(Cancellation);
        var json = (await JsonNode.ParseAsync(description, cancellationToken: Cancellation))!;
        Assert.Equal(1, (int)json["format"]!);
        Assert.Equal(names.Count(name => name.StartsWith("originals/", StringComparison.Ordinal)), (int)json["originals"]!);
        Assert.StartsWith("2", (string)json["migration"]!, StringComparison.Ordinal);
    }

    [Fact]
    [Requirement("OPS-04")]
    public async Task Restoring_into_a_data_folder_that_is_not_empty_is_refused_and_changes_nothing()
    {
        await FieldWithConflictAsync();
        var backup = await BackupAsync();
        var target = Path.Combine(_temporary, "not-empty");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "notes.txt"), "mine", Cancellation);

        var (exitCode, _, error) = await RunAsync(target, "restore", backup);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not empty", error, StringComparison.Ordinal);
        Assert.Equal(["notes.txt"], Directory.EnumerateFileSystemEntries(target).Select(Path.GetFileName));
    }

    [Fact]
    [Requirement("OPS-04")]
    public async Task A_backup_of_a_newer_AgFieldHub_is_refused()
    {
        await FieldWithConflictAsync();
        var backup = await BackupAsync();
        await ChangeDescriptionAsync(backup, json => json["migration"] = "29991231235959_FromTheFuture");
        var target = Path.Combine(_temporary, "newer");

        var (exitCode, _, error) = await RunAsync(target, "restore", backup);

        Assert.Equal(1, exitCode);
        Assert.Contains("newer than this AgFieldHub", error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any());
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("originals/../../outside.txt")]
    [InlineData("notes.txt")]
    [Requirement("OPS-04")]
    public async Task A_file_with_unexpected_entries_is_not_restored(string entryName)
    {
        await FieldWithConflictAsync();
        var backup = await BackupAsync();
        await using (var zip = await ZipFile.OpenAsync(backup, ZipArchiveMode.Update, Cancellation))
        {
            await using var stream = await zip.CreateEntry(entryName).OpenAsync(Cancellation);
            stream.Write("unexpected"u8);
        }

        var target = Path.Combine(_temporary, "data", "inner");

        var (exitCode, _, error) = await RunAsync(target, "restore", backup);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not an AgFieldHub backup", error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(target));
        Assert.False(File.Exists(Path.Combine(_temporary, "data", "outside.txt")));
        Assert.False(File.Exists(Path.Combine(_temporary, "outside.txt")));
    }

    [Fact]
    [Requirement("OPS-04")]
    public async Task A_file_that_is_not_a_backup_is_refused()
    {
        var file = Path.Combine(_temporary, "agfieldhub.db");
        Directory.CreateDirectory(_temporary);
        await File.WriteAllTextAsync(file, "not a zip file", Cancellation);

        var (exitCode, _, error) = await RunAsync(Path.Combine(_temporary, "target"), "restore", file);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not an AgFieldHub backup", error, StringComparison.Ordinal);
    }

    [Fact]
    [Requirement("OPS-03")]
    public async Task Backup_fails_without_a_database()
    {
        var (exitCode, _, error) = await RunAsync(Path.Combine(_temporary, "empty"), "backup");

        Assert.Equal(1, exitCode);
        Assert.Contains("There is no AgFieldHub database", error, StringComparison.Ordinal);
    }

    [Fact]
    [Requirement("OPS-03")]
    public async Task The_daily_run_backs_up_into_the_backup_folder_and_then_cleans_up()
    {
        await FieldWithConflictAsync();
        var orphan = Path.Combine(_source.DataFolderPath, "originals", "aa", "aa", new string('a', 64));
        Directory.CreateDirectory(Path.GetDirectoryName(orphan)!);
        await File.WriteAllTextAsync(orphan, "orphan", Cancellation);
        var service = new MaintenanceService(
            _source.Services, _source.Services.GetRequiredService<DataFolder>(), _source.Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MaintenanceService>.Instance);

        await service.RunAsync(Cancellation);

        var backup = Assert.Single(Directory.GetFiles(Path.Combine(_source.DataFolderPath, "backups")));
        Assert.Matches(@"agfieldhub-backup-\d{8}T\d{6}Z\.zip$", backup);
        Assert.False(File.Exists(orphan));

        // The orphan was still there when the backup was made, which runs first.
        await using var zip = await ZipFile.OpenReadAsync(backup, Cancellation);
        Assert.NotNull(zip.GetEntry($"originals/aa/aa/{new string('a', 64)}"));
    }

    [Fact]
    public async Task The_server_runs_the_daily_backup_and_cleanup()
    {
        await using var server = new AgFieldHubFactory { RunMaintenance = true };

        Assert.Single(server.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<MaintenanceService>());
    }

    /// <summary>A user with two devices and a field in conflict: uploads, a download, and a conflicting boundary change.</summary>
    private async Task<TestDevice> FieldWithConflictAsync()
    {
        var user = await _source.AddUserAsync();
        var firstDevice = await _source.AddDeviceAsync(user.Id, "Tractor");
        using var first = _source.CreateClient(firstDevice);
        using var second = _source.CreateClient(await _source.AddDeviceAsync(user.Id, "Second tractor"));
        var externalId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, _source.Clock, externalId, AgShareUploads.Field("North", 100, lines: ("AB 1", 10)));
        _source.Clock.Advance(TimeSpan.FromHours(1));

        (await second.GetAsync("/api/fields", Cancellation)).Dispose();
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        _source.Clock.Advance(TimeSpan.FromSeconds(5));
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        _source.Clock.Advance(TimeSpan.FromHours(1));

        await AgShareUploads.FullUploadAsync(first, _source.Clock, externalId, AgShareUploads.Field("North", 120, lines: ("AB 1", 20)));
        _source.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.PatchBoundaryAsync(second, externalId, AgShareUploads.Field("North", 150, lines: ("AB 1", 10)));

        // A session of the web interface, which the backup keeps.
        using var browser = await _source.CreateLoggedInClientAsync(user);

        await using var scope = _source.Services.CreateAsyncScope();
        Assert.Equal(1, scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Conflicts.Count());
        return firstDevice;
    }

    /// <summary>Runs the backup command against the running server's data folder, and returns the backup's path.</summary>
    private async Task<string> BackupAsync(bool intoBackupFolder = false)
    {
        string[] args = intoBackupFolder ? ["backup"] : ["backup", "--to", Path.Combine(_temporary, "backups")];
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await new ManagementCommands(_source.Services, output, error).InvokeAsync(args);
        Assert.True(exitCode == 0, error.ToString());
        const string prefix = "Created the backup: ";
        var line = Assert.Single(output.ToString().Split(Environment.NewLine), line => line.StartsWith(prefix, StringComparison.Ordinal));
        var path = line[prefix.Length..];
        Assert.True(File.Exists(path));
        return path;
    }

    /// <summary>Runs a command as the program does, against a data folder in which no server runs.</summary>
    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string dataFolder, params string[] args)
    {
        await using var services = new ServiceCollection()
            .AddSingleton(new DataFolder(dataFolder))
            .AddSingleton(TimeProvider.System)
            .AddAgFieldHubStorage()
            .BuildServiceProvider();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await new ManagementCommands(services, output, error).InvokeAsync(args);
        SqliteConnection.ClearAllPools();
        return (exitCode, output.ToString(), error.ToString());
    }

    private static async Task ChangeDescriptionAsync(string backup, Action<JsonNode> change)
    {
        await using var zip = await ZipFile.OpenAsync(backup, ZipArchiveMode.Update, Cancellation);
        var entry = zip.GetEntry("backup.json")!;
        JsonNode json;
        await using (var stream = await entry.OpenAsync(Cancellation))
        {
            json = (await JsonNode.ParseAsync(stream, cancellationToken: Cancellation))!;
        }

        change(json);
        entry.Delete();
        await using var target = await zip.CreateEntry("backup.json").OpenAsync(Cancellation);
        await JsonSerializer.SerializeAsync(target, json, cancellationToken: Cancellation);
    }

    /// <summary>Every row of every table, as text.</summary>
    private static async Task<Dictionary<string, List<string>>> ReadDatabaseAsync(string dataFolder)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataFolder, "agfieldhub.db"),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        await connection.OpenAsync(Cancellation);
        var tables = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
            await using var reader = await command.ExecuteReaderAsync(Cancellation);
            while (await reader.ReadAsync(Cancellation))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            var rows = new List<string>();
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\" ORDER BY rowid";
            await using var reader = await command.ExecuteReaderAsync(Cancellation);
            while (await reader.ReadAsync(Cancellation))
            {
                rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "null" : Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "")))));
            }

            result[table] = rows;
        }

        Assert.NotEmpty(result["Versions"]);
        return result;
    }

    private static Dictionary<string, string> ReadFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(folder, path), path => Convert.ToHexString(File.ReadAllBytes(path)), StringComparer.Ordinal);
}
