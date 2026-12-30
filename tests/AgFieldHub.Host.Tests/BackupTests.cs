using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [Requirement("OPS-04")]
    public async Task The_backup_folder_may_stay_and_is_never_changed(bool interrupted, int expectedExitCode)
    {
        await FieldWithConflictAsync();
        var target = Path.Combine(_temporary, "with-backups");
        var backup = Path.Combine(target, "backups", "kept.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.Copy(await BackupAsync(), backup);
        if (interrupted)
        {
            Directory.CreateDirectory(Path.Combine(target, "restore-in-progress"));
        }

        if (expectedExitCode != 0)
        {
            // Damaged, which shows only while it is unpacked.
            await DamageAsync(backup);
        }

        var content = await File.ReadAllBytesAsync(backup, Cancellation);
        var (exitCode, _, error) = await RunAsync(target, "restore", backup);

        Assert.True(exitCode == expectedExitCode, error);
        Assert.Equal(content, await File.ReadAllBytesAsync(backup, Cancellation));
        Assert.Equal(expectedExitCode == 0, File.Exists(Path.Combine(target, "agfieldhub.db")));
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
    [InlineData("originals/aa/bb/ccccdddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd")]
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
    public async Task A_backup_with_a_damaged_entry_is_refused_and_leaves_the_folder_empty()
    {
        await FieldWithConflictAsync();
        var backup = await BackupAsync();
        await DamageAsync(backup);
        var target = Path.Combine(_temporary, "damaged");

        var (exitCode, _, error) = await RunAsync(target, "restore", backup);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not an AgFieldHub backup, or it is damaged", error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(target));
    }

    /// <summary>Otherwise, the first daily run would delete what the backup may have been restored for.</summary>
    [Fact]
    [Requirement("OPS-04")]
    [Requirement("FRM-08")]
    [Requirement("ACC-09")]
    public async Task Deletions_get_a_new_period_with_a_restore()
    {
        var (overdueFarm, soonFarm, keptFarm) = (await _source.AddUserWithDeviceAsync(), await _source.AddUserWithDeviceAsync(), await _source.AddUserWithDeviceAsync());
        var before = DateTimeOffset.UtcNow;
        await using (var scope = _source.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            foreach (var (device, dueAt) in new[] { (overdueFarm, before.AddMinutes(-1)), (soonFarm, before.AddHours(1)) })
            {
                await db.Farms.Where(farm => farm.Id == device.FarmId)
                    .ExecuteUpdateAsync(set => set.SetProperty(farm => farm.DeletionDueAt, dueAt), Cancellation);
                await db.Users.Where(user => user.Id == device.UserId)
                    .ExecuteUpdateAsync(set => set.SetProperty(user => user.DeletionDueAt, dueAt), Cancellation);
            }
        }

        var backup = await BackupAsync();
        await _source.DisposeServerAsync();
        var target = Path.Combine(_temporary, "restored");

        var (exitCode, output, error) = await RunAsync(target, "restore", backup);

        Assert.True(exitCode == 0, error);
        Assert.Contains("are to be deleted: 4.", output, StringComparison.Ordinal);
        await using var restored = new AgFieldHubFactory { DataFolderPath = target };
        await using var after = restored.Services.CreateAsyncScope();
        var data = after.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var farms = await data.Farms.ToDictionaryAsync(farm => farm.Id, farm => farm.DeletionDueAt, Cancellation);
        var users = await data.Users.ToDictionaryAsync(user => user.Id, user => user.DeletionDueAt, Cancellation);
        Assert.InRange(farms[overdueFarm.FarmId]!.Value, before.AddDays(7), DateTimeOffset.UtcNow.AddDays(7));
        Assert.Equal(farms[overdueFarm.FarmId], users[overdueFarm.UserId]);
        // Also those not due yet, so that a farm does not go earlier with the account of its only member.
        Assert.Equal((farms[overdueFarm.FarmId], farms[overdueFarm.FarmId]), (farms[soonFarm.FarmId], users[soonFarm.UserId]));
        Assert.Null(farms[keptFarm.FarmId]);
        Assert.Null(users[keptFarm.UserId]);
    }

    /// <summary>In version 0.9, accounts could be deleted, and there were no farms.</summary>
    [Fact]
    [Requirement("OPS-04")]
    public async Task An_overdue_deletion_in_a_backup_of_version_0_9_gets_a_new_period()
    {
        var folder = Path.Combine(_temporary, "0.9");
        var fixture = Path.Combine(AppContext.BaseDirectory, "Upgrades", "0.9.0.zip");
        Directory.CreateDirectory(folder);
        var backup = Path.Combine(folder, "backup.zip");
        File.Copy(fixture, backup);
        await using (var zip = await ZipFile.OpenAsync(backup, ZipArchiveMode.Update, Cancellation))
        {
            var database = Path.Combine(folder, "agfieldhub.db");
            await zip.GetEntry("agfieldhub.db")!.ExtractToFileAsync(database, Cancellation);
            await using (var connection = new SqliteConnection($"Data Source={database};Pooling=False"))
            {
                await connection.OpenAsync(Cancellation);
                await using var command = connection.CreateCommand();
                command.CommandText = $"UPDATE AspNetUsers SET DeletionDueAt = {DateTimeOffset.UtcNow.AddDays(-1).UtcTicks}";
                Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancellation));
            }

            zip.GetEntry("agfieldhub.db")!.Delete();
            await zip.CreateEntryFromFileAsync(database, "agfieldhub.db", Cancellation);
        }

        var (exitCode, output, error) = await RunAsync(Path.Combine(_temporary, "restored"), "restore", backup);

        Assert.True(exitCode == 0, error);
        Assert.Contains("are to be deleted: 1.", output, StringComparison.Ordinal);
    }

    [Fact]
    [Requirement("OPS-04")]
    public async Task An_interrupted_restore_is_started_over()
    {
        await FieldWithConflictAsync();
        var backup = await BackupAsync();
        await _source.DisposeServerAsync();

        // A power loss during a restore left the unpacked files and part of the result.
        var target = Path.Combine(_temporary, "interrupted");
        Directory.CreateDirectory(Path.Combine(target, "restore-in-progress", "originals"));
        Directory.CreateDirectory(Path.Combine(target, "keys"));
        await File.WriteAllTextAsync(Path.Combine(target, "keys", "key-old.xml"), "<key/>", Cancellation);

        var (exitCode, _, error) = await RunAsync(target, "restore", backup);

        Assert.True(exitCode == 0, error);
        Assert.Equal(await ReadDatabaseAsync(_source.DataFolderPath), await ReadDatabaseAsync(target));
        Assert.Equal(ReadFiles(Path.Combine(_source.DataFolderPath, "keys")), ReadFiles(Path.Combine(target, "keys")));
        Assert.False(Directory.Exists(Path.Combine(target, "restore-in-progress")));
    }

    [Fact]
    [Requirement("NFR-01")]
    public async Task A_backup_made_during_uploads_restores_to_a_consistent_installation()
    {
        var device = await _source.AddUserWithDeviceAsync();
        using var client = _source.CreateClient(device);
        using var uploading = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        var uploaded = 0;
        var uploads = Task.Run(async () =>
        {
            for (var i = 0; !uploading.IsCancellationRequested; i++)
            {
                await AgShareUploads.FullUploadAsync(client, _source.Clock, Guid.NewGuid(), AgShareUploads.Field($"Field {i}", 50 + i));
                Interlocked.Increment(ref uploaded);
            }
        }, Cancellation);

        // The backup starts once uploads are under way, however long the first ones take, and uploads go on until after it.
        while (Volatile.Read(ref uploaded) < 3)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), Cancellation);
        }

        string backup;
        int before;
        try
        {
            before = Volatile.Read(ref uploaded);
            backup = await BackupAsync();
            var after = Volatile.Read(ref uploaded);
            while (Volatile.Read(ref uploaded) < after + 2)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), Cancellation);
            }
        }
        finally
        {
            await uploading.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => uploads).ContinueWith(_ => { }, TaskScheduler.Default);
        }

        var target = Path.Combine(_temporary, "during-uploads");
        var (exitCode, _, error) = await RunAsync(target, "restore", backup);
        Assert.True(exitCode == 0, error);

        // Every original the restored database refers to is there, and the database itself is sound.
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(target, "agfieldhub.db"), Pooling = false }.ToString());
        await connection.OpenAsync(Cancellation);
        await using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", (string?)await check.ExecuteScalarAsync(Cancellation));
        await using var referenced = connection.CreateCommand();
        referenced.CommandText = "SELECT OriginalHash FROM Versions WHERE OriginalHash IS NOT NULL UNION SELECT OriginalHash FROM Receipts WHERE OriginalHash IS NOT NULL";
        await using var reader = await referenced.ExecuteReaderAsync(Cancellation);
        var count = 0;
        while (await reader.ReadAsync(Cancellation))
        {
            var hash = reader.GetString(0);
            Assert.True(File.Exists(Path.Combine(target, "originals", hash[..2], hash[2..4], hash)), hash);
            count++;
        }

        Assert.True(count >= before, $"{count} originals in the backup, {before} uploads before it.");
    }

    [Fact]
    [Requirement("OPS-03")]
    public async Task A_backup_works_with_a_lock_file_it_cannot_write_and_removes_leftovers_of_interrupted_backups()
    {
        await FieldWithConflictAsync();
        var lockFile = Path.Combine(_source.DataFolderPath, "maintenance.lock");
        await File.WriteAllTextAsync(lockFile, "", Cancellation);
        File.SetAttributes(lockFile, FileAttributes.ReadOnly);
        var backups = Path.Combine(_source.DataFolderPath, "backups");
        Directory.CreateDirectory(backups);
        var leftover = Path.Combine(backups, "agfieldhub-backup-20261120T030000Z.zip.db.partial.copying-journal");
        await File.WriteAllTextAsync(leftover, "", Cancellation);

        try
        {
            await BackupAsync(intoBackupFolder: true);
        }
        finally
        {
            File.SetAttributes(lockFile, FileAttributes.Normal);
        }

        Assert.False(File.Exists(leftover));
        Assert.Single(Directory.GetFiles(backups));
    }

    [Fact]
    [Requirement("OPS-03")]
    public async Task A_second_server_on_the_same_data_folder_is_refused()
    {
        _ = _source.Services;
        await using var second = new AgFieldHubFactory { DataFolderPath = _source.DataFolderPath };

        // The test host reports the failed start in its own way; the message is checked with the program itself.
        Assert.ThrowsAny<Exception>(() => second.Services);

        using var client = _source.CreateClient();
        using var response = await client.GetAsync("/app/api/session", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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

        Assert.True(await service.RunAsync(Cancellation));

        var backup = Assert.Single(Directory.GetFiles(Path.Combine(_source.DataFolderPath, "backups")));
        Assert.Matches(@"agfieldhub-backup-\d{8}T\d{6}Z\.zip$", backup);
        Assert.False(File.Exists(orphan));

        // The orphan was still there when the backup was made, which runs first.
        await using var zip = await ZipFile.OpenReadAsync(backup, Cancellation);
        Assert.NotNull(zip.GetEntry($"originals/aa/aa/{new string('a', 64)}"));
    }

    [Fact]
    [Requirement("OPS-03")]
    public async Task A_failed_daily_backup_is_reported_and_the_cleanup_still_runs()
    {
        await FieldWithConflictAsync();
        await File.WriteAllTextAsync(Path.Combine(_source.DataFolderPath, "backups"), "a file where the backup folder should be", Cancellation);
        var orphan = Path.Combine(_source.DataFolderPath, "originals", "aa", "aa", new string('a', 64));
        Directory.CreateDirectory(Path.GetDirectoryName(orphan)!);
        await File.WriteAllTextAsync(orphan, "orphan", Cancellation);
        var service = new MaintenanceService(
            _source.Services, _source.Services.GetRequiredService<DataFolder>(), _source.Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MaintenanceService>.Instance);

        Assert.False(await service.RunAsync(Cancellation));

        Assert.False(File.Exists(orphan));
    }

    [Fact]
    public async Task The_server_runs_the_daily_backup_and_cleanup()
    {
        await using var server = new AgFieldHubFactory { RunMaintenance = true };

        Assert.Single(server.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<MaintenanceService>());
    }

    /// <summary>Adds an entry whose content no longer matches its checksum.</summary>
    private static async Task DamageAsync(string backup)
    {
        var hash = new string('e', 64);
        await using (var zip = await ZipFile.OpenAsync(backup, ZipArchiveMode.Update, Cancellation))
        {
            var entry = zip.CreateEntry($"originals/ee/ee/{hash}", CompressionLevel.NoCompression);
            await using var stream = await entry.OpenAsync(Cancellation);
            stream.Write("content-before-the-damage"u8);
        }

        // One stored byte changes, as on a failing disk: the entry's checksum no longer matches.
        var bytes = await File.ReadAllBytesAsync(backup, Cancellation);
        var at = bytes.AsSpan().IndexOf("content-before-the-damage"u8);
        bytes[at] ^= 0x20;
        await File.WriteAllBytesAsync(backup, bytes, Cancellation);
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
