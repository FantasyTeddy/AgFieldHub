using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace AgFieldHub.Storage.Maintenance;

/// <summary>The description inside a backup (ADR-0019).</summary>
/// <param name="Format">The layout of the backup file. Restoring refuses a format it does not know.</param>
/// <param name="AgFieldHubVersion">The version of AgFieldHub that wrote the backup.</param>
/// <param name="CreatedAt">When the database was copied.</param>
/// <param name="Migration">The last database migration applied in the copied database.</param>
/// <param name="Originals">The number of original files in the backup.</param>
public sealed record BackupDescription(int Format, string AgFieldHubVersion, DateTimeOffset CreatedAt, string? Migration, int Originals);

/// <summary>Why a backup was made. Backups made before an update are kept apart from the daily ones (architecture 6.4).</summary>
public enum BackupKind
{
    /// <summary>A scheduled backup, or one made on demand or by command.</summary>
    Daily,

    /// <summary>A backup made before the database is migrated to a new version (OPS-05).</summary>
    BeforeUpdate,
}

/// <summary>The names and the layout of backup files.</summary>
public static partial class BackupFile
{
    public const int CurrentFormat = 1;

    public const string DescriptionEntry = "backup.json";

    public const string DatabaseEntry = "agfieldhub.db";

    public const string OriginalsPrefix = "originals/";

    public const string KeysPrefix = "keys/";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// The file name of a backup created at the given time, for example <c>agfieldhub-backup-20261121T030000Z.zip</c>, or
    /// <c>agfieldhub-backup-20261121T030000Z-before-update.zip</c> for a backup made before an update.
    /// </summary>
    public static string GetName(DateTimeOffset createdAt, BackupKind kind = BackupKind.Daily) =>
        $"agfieldhub-backup-{createdAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}{Suffix(kind)}.zip";

    /// <summary>The time in the file name of a backup of the given kind, or null for other files.</summary>
    public static DateTimeOffset? GetTime(string fileName, BackupKind kind = BackupKind.Daily)
    {
        var match = NamePattern().Match(fileName);
        return match.Success && match.Groups[3].Value == Suffix(kind)
            && DateTimeOffset.TryParseExact(match.Groups[1].Value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time
            : null;
    }

    /// <summary>The number of a backup among those made in the same second: 1 for the first, then 2, 3 and so on.</summary>
    public static int GetNumber(string fileName)
    {
        var match = NamePattern().Match(fileName);
        return match.Success && match.Groups[2].Success ? int.Parse(match.Groups[2].Value[1..], CultureInfo.InvariantCulture) : 1;
    }

    /// <summary>The name of the backup with a number, for a further backup in the same second.</summary>
    internal static string WithNumber(string name, int number, BackupKind kind)
    {
        var suffix = Suffix(kind) + ".zip";
        return $"{name[..^suffix.Length]}-{number}{suffix}";
    }

    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";

    private static string Suffix(BackupKind kind) => kind == BackupKind.BeforeUpdate ? "-before-update" : "";

    /// <summary>The version of this AgFieldHub, as written into backups.</summary>
    public static string ProgramVersion { get; } =
        typeof(BackupFile).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    [GeneratedRegex(@"^agfieldhub-backup-(\d{8}T\d{6}Z)(-\d+)?(-before-update)?\.zip$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}

/// <summary>
/// Writes backups: a consistent copy of the database, then all originals and the keys, in one zip file
/// (ADR-0012, ADR-0019, architecture section 6.4).
/// </summary>
public sealed class BackupWriter(DataFolder dataFolder, MaintenanceLock maintenanceLock, TimeProvider time)
{
    /// <summary>
    /// Writes a backup into the folder and returns its path. The folder is created if needed. Waits for a running cleanup
    /// or another backup to finish. With <paramref name="applyRetention"/>, older backups in the folder are then deleted
    /// according to <see cref="BackupRetention"/>.
    /// </summary>
    public async Task<string> WriteAsync(string folder, bool applyRetention, CancellationToken cancellationToken)
    {
        using var held = await maintenanceLock.AcquireAsync(cancellationToken);
        return await WriteHeldAsync(folder, BackupKind.Daily, applyRetention, cancellationToken);
    }

    /// <summary>Writes a backup while the caller holds the <see cref="MaintenanceLock"/>.</summary>
    internal async Task<string> WriteHeldAsync(string folder, BackupKind kind, bool applyRetention, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        DeletePartialFiles(folder);

        var createdAt = time.GetUtcNow();
        var path = GetFreePath(folder, createdAt, kind);
        var partial = path + ".partial";
        var databaseCopy = path + ".db.partial";

        // Before an update, no requests are answered yet, so nothing needs to get its turn.
        var pace = new DiskPace(considerate: kind == BackupKind.Daily);
        try
        {
            // SQLite's online backup copies a consistent state while the server keeps running. Originals are never changed
            // and only the cleanup deletes them, which cannot run now, so every original the copy refers to is still there.
            CopyDatabase(dataFolder.DatabaseFile, databaseCopy, pace, cancellationToken);
            var migration = ReadLastMigration(databaseCopy);

            await using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await using (var zip = new ZipArchive(new PacedStream(stream, pace), ZipArchiveMode.Create, leaveOpen: true))
                {
                    await AddFileAsync(zip, databaseCopy, BackupFile.DatabaseEntry, cancellationToken);
                    var originals = await AddFolderAsync(zip, dataFolder.OriginalsFolder, BackupFile.OriginalsPrefix, cancellationToken);
                    await AddFolderAsync(zip, dataFolder.KeysFolder, BackupFile.KeysPrefix, cancellationToken);

                    var description = new BackupDescription(
                        BackupFile.CurrentFormat, BackupFile.ProgramVersion, createdAt, migration, originals);
                    var entry = zip.CreateEntry(BackupFile.DescriptionEntry, CompressionLevel.Optimal);
                    await using var entryStream = await entry.OpenAsync(cancellationToken);
                    await JsonSerializer.SerializeAsync(entryStream, description, BackupFile.Json, cancellationToken);
                }

                stream.Flush(flushToDisk: true);
            }

            // Only a complete backup gets its final name.
            File.Move(partial, path);
            if (applyRetention)
            {
                BackupRetention.Apply(folder, createdAt, time.LocalTimeZone, keep: path);
            }

            return path;
        }
        finally
        {
            File.Delete(partial);
            File.Delete(databaseCopy);
        }
    }

    /// <summary>
    /// Copies a database with SQLite's online backup, which is safe while the database is in use. The copy is one
    /// self-contained file: write-ahead logging is switched off in it, so none of its content is left in a separate log.
    /// </summary>
    /// <remarks>
    /// The copy is written under a temporary name and renamed when complete, so a file under the destination name is never
    /// a partial copy, also after a power loss. What an interrupted copy leaves starts with the destination name followed by
    /// <see cref="CopySuffix"/>.
    /// </remarks>
    internal static void CopyDatabase(
        string source, string destination, DiskPace? pace = null, CancellationToken cancellationToken = default)
    {
        pace ??= new DiskPace(considerate: false);
        var temporary = destination + CopySuffix;
        using (var from = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString()))
        using (var to = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = temporary, Pooling = false }.ToString()))
        {
            from.Open();
            to.Open();

            // Microsoft.Data.Sqlite waits for locks only within its commands; the online backup is no command, so without a
            // busy timeout it fails at once when another connection holds a lock for a moment, as the server's writes and
            // checkpoints do ("database is locked", found by a backup during uploads).
            foreach (var connection in new[] { from, to })
            {
                using var timeout = connection.CreateCommand();
                timeout.CommandText = $"PRAGMA busy_timeout = {(int)BusyTimeout.TotalMilliseconds};";
                timeout.ExecuteNonQuery();
            }

            CopyPages(from, to, temporary, pace, cancellationToken);
            using var command = to.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=DELETE;";
            command.ExecuteNonQuery();
        }

        File.Move(temporary, destination, overwrite: true);
    }

    /// <summary>
    /// Copies the pages in portions. The open transaction keeps the source as it was at the start: without it, SQLite would
    /// start over whenever the server writes between two portions.
    /// </summary>
    private static void CopyPages(SqliteConnection from, SqliteConnection to, string file, DiskPace pace, CancellationToken cancellationToken)
    {
        using var transaction = from.BeginTransaction(deferred: true);
        using (var command = from.CreateCommand())
        {
            // A deferred transaction starts with its first read.
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master;";
            command.ExecuteScalar();
        }

        using var backup = raw.sqlite3_backup_init(to.Handle, "main", from.Handle, "main");
        if (backup.IsInvalid)
        {
            SqliteException.ThrowExceptionForRC(raw.sqlite3_errcode(to.Handle), to.Handle);
        }

        using var written = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        int result;
        while ((result = raw.sqlite3_backup_step(backup, PagesPerPortion)) == raw.SQLITE_OK)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pace.AfterWriting(written, PagesPerPortion * 4096);
        }

        if (result != raw.SQLITE_DONE)
        {
            SqliteException.ThrowExceptionForRC(result, to.Handle);
        }
    }

    private const int PagesPerPortion = 256;

    /// <summary>How long the database copy waits for a lock held by another connection.</summary>
    internal static readonly TimeSpan BusyTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The ending of the temporary file of <see cref="CopyDatabase"/>.</summary>
    internal const string CopySuffix = ".copying";

    private static string? ReadLastMigration(string database)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC LIMIT 1";
        return command.ExecuteScalar() as string;
    }

    private static async Task AddFileAsync(ZipArchive zip, string path, string name, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = File.GetLastWriteTimeUtc(path);
        await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
        await using var target = await entry.OpenAsync(cancellationToken);
        await source.CopyToAsync(target, cancellationToken);
    }

    /// <summary>Adds all files of a folder, without temporary files of writes in progress. Returns the number of files.</summary>
    private static async Task<int> AddFolderAsync(ZipArchive zip, string folder, string prefix, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var count = 0;
        foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (path.EndsWith(".tmp", StringComparison.Ordinal))
            {
                continue;
            }

            var name = prefix + Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/');
            await AddFileAsync(zip, path, name, cancellationToken);
            count++;
        }

        return count;
    }

    /// <summary>A path for a new backup. Two backups within the same second get a number.</summary>
    private static string GetFreePath(string folder, DateTimeOffset createdAt, BackupKind kind)
    {
        var name = BackupFile.GetName(createdAt, kind);
        var path = Path.Combine(folder, name);
        for (var number = 2; File.Exists(path); number++)
        {
            path = Path.Combine(folder, BackupFile.WithNumber(name, number, kind));
        }

        return path;
    }

    /// <summary>Removes what an interrupted backup left behind. Only one backup runs at a time, so none of it is in use.</summary>
    private static void DeletePartialFiles(string folder)
    {
        // The zip file and the database copy, with what SQLite leaves of an interrupted copy.
        foreach (var path in Directory.EnumerateFiles(folder, "agfieldhub-backup-*.partial*"))
        {
            File.Delete(path);
        }
    }
}
