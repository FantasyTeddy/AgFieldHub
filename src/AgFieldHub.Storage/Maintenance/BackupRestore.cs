using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Operations;
using Microsoft.Data.Sqlite;

namespace AgFieldHub.Storage.Maintenance;

/// <summary>A backup that cannot be restored, with a message for the operator.</summary>
public sealed class BackupRestoreException(string message) : Exception(message);

/// <summary>
/// A restored backup. <paramref name="Postponed"/> is how many farms and accounts would have been deleted earlier, and are now deleted
/// at <paramref name="DeletionDueAt"/>.
/// </summary>
public sealed record RestoredBackup(BackupDescription Description, int Postponed, DateTimeOffset DeletionDueAt);

/// <summary>Unpacks a backup into an empty data folder (OPS-04, architecture section 6.4).</summary>
public static partial class BackupRestore
{
    /// <summary>The folder inside the data folder into which a backup is unpacked. While it exists, the restore is unfinished.</summary>
    public const string UnfinishedFolder = "restore-in-progress";

    /// <summary>Whether a restore into the data folder was interrupted. AgFieldHub does not start on such a folder.</summary>
    public static bool IsUnfinished(DataFolder dataFolder) => Directory.Exists(Path.Combine(dataFolder.Path, UnfinishedFolder));

    /// <summary>
    /// Restores the backup file into the data folder, which must be empty, missing, or left by an interrupted restore. Its
    /// backup folder does not count and is left as it is: with Docker, it may be a folder of its own. A
    /// backup of a newer AgFieldHub is refused, recognised by a database migration that is not among
    /// <paramref name="knownMigrations"/>, the migrations of this AgFieldHub. A backup of an older one is restored as it is
    /// and migrated on the next start (OPS-05). Farms and accounts that are to be deleted get a new period from
    /// <paramref name="now"/>, in which it can be cancelled.
    /// </summary>
    /// <remarks>
    /// The backup is unpacked into <see cref="UnfinishedFolder"/> and then moved into place, the database last. If the
    /// restore is interrupted, for example by a power loss, the folder shows it, and a new restore starts over.
    /// </remarks>
    public static async Task<RestoredBackup> RestoreAsync(
        string backupFile, DataFolder dataFolder, IReadOnlyCollection<string> knownMigrations, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (Directory.Exists(dataFolder.Path)
            && Directory.EnumerateFileSystemEntries(dataFolder.Path).Any(entry => !IsBackupsFolder(entry, dataFolder))
            && !IsUnfinished(dataFolder))
        {
            throw new BackupRestoreException(
                $"The data folder {dataFolder.Path} is not empty. A backup is restored only into an empty data folder; only its folder \"backups\" may stay.");
        }

        if (!File.Exists(backupFile))
        {
            throw new BackupRestoreException($"The file {backupFile} does not exist.");
        }

        await using var file = File.OpenRead(backupFile);
        ZipArchive zip;
        try
        {
            zip = await ZipArchive.CreateAsync(file, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken);
        }
        catch (InvalidDataException)
        {
            throw NotABackup(backupFile);
        }

        await using (zip)
        {
            var description = await ReadDescriptionAsync(zip, backupFile, cancellationToken);
            if (description.Format < BackupFile.CurrentFormat)
            {
                throw NotABackup(backupFile);
            }

            if (description.Format > BackupFile.CurrentFormat
                || (description.Migration is { } migration && !knownMigrations.Contains(migration)))
            {
                throw new BackupRestoreException(
                    $"The backup was made by AgFieldHub {description.AgFieldHubVersion}, which is newer than this AgFieldHub ({BackupFile.ProgramVersion}). Restore it with that version or a later one.");
            }

            if (zip.GetEntry(BackupFile.DatabaseEntry) is null || zip.Entries.Any(entry => !IsKnownEntry(entry.FullName)))
            {
                throw NotABackup(backupFile);
            }

            // Everything in a folder left by an interrupted restore came from that restore.
            var createdFolder = !Directory.Exists(dataFolder.Path);
            if (!createdFolder)
            {
                ClearFolder(dataFolder, deleteFolder: false);
            }

            var unpacked = Path.Combine(dataFolder.Path, UnfinishedFolder);
            var dueAt = now + AccountDeletion.Period;
            int postponed;
            try
            {
                Directory.CreateDirectory(unpacked);
                foreach (var entry in zip.Entries.Where(entry => entry.FullName != BackupFile.DescriptionEntry))
                {
                    var path = Path.Combine(unpacked, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await entry.ExtractToFileAsync(path, overwrite: false, cancellationToken);
                }

                postponed = await PostponeDeletionsAsync(Path.Combine(unpacked, BackupFile.DatabaseEntry), dueAt, cancellationToken);

                foreach (var folder in new[] { "originals", "keys" })
                {
                    var source = Path.Combine(unpacked, folder);
                    if (Directory.Exists(source))
                    {
                        Directory.Move(source, Path.Combine(dataFolder.Path, folder));
                    }
                }

                File.Move(Path.Combine(unpacked, BackupFile.DatabaseEntry), dataFolder.DatabaseFile);
                Directory.Delete(unpacked, recursive: true);
            }
            catch (Exception exception)
            {
                // Only backups were in the data folder before, so everything else in it came from this restore.
                ClearFolder(dataFolder, createdFolder);

                // A damaged entry (wrong checksum, cut off) is found only while it is unpacked.
                if (exception is InvalidDataException or SqliteException { SqliteErrorCode: SqliteCorrupt or SqliteNotADatabase })
                {
                    throw NotABackup(backupFile);
                }

                throw;
            }

            return new RestoredBackup(description, postponed, dueAt);
        }
    }

    /// <summary>
    /// Without this, one of the first daily runs would delete what the backup may have been restored for (FRM-08, ACC-09). All get the same
    /// date, also those not due yet: a farm goes with the account of its only member. The database can be of any earlier version, so this
    /// is plain SQL and leaves out a table that has no such date yet.
    /// </summary>
    private static async Task<int> PostponeDeletionsAsync(string database, DateTimeOffset dueAt, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.Transaction = (SqliteTransaction)transaction;
        command.Parameters.AddWithValue("$dueAt", dueAt.UtcTicks);
        var postponed = 0;
        foreach (var table in new[] { "AspNetUsers", "Farms" })
        {
            command.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = 'DeletionDueAt'";
            if ((long)(await command.ExecuteScalarAsync(cancellationToken))! == 1)
            {
                command.CommandText = $"UPDATE {table} SET DeletionDueAt = $dueAt WHERE DeletionDueAt < $dueAt";
                postponed += await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return postponed;
    }

    private static async Task<BackupDescription> ReadDescriptionAsync(ZipArchive zip, string backupFile, CancellationToken cancellationToken)
    {
        if (zip.GetEntry(BackupFile.DescriptionEntry) is not { } entry)
        {
            throw NotABackup(backupFile);
        }

        try
        {
            await using var stream = await entry.OpenAsync(cancellationToken);
            return await JsonSerializer.DeserializeAsync<BackupDescription>(stream, BackupFile.Json, cancellationToken)
                ?? throw NotABackup(backupFile);
        }
        catch (JsonException)
        {
            throw NotABackup(backupFile);
        }
    }

    /// <summary>
    /// Only the files a backup contains are unpacked: the database, originals named by their hash, and key files. This also
    /// keeps an entry from writing outside the data folder.
    /// </summary>
    private static bool IsKnownEntry(string name) =>
        name == BackupFile.DescriptionEntry || name == BackupFile.DatabaseEntry || OriginalEntry().IsMatch(name) || KeyEntry().IsMatch(name);

    private static BackupRestoreException NotABackup(string backupFile) =>
        new($"The file {backupFile} is not an AgFieldHub backup, or it is damaged.");

    private static bool IsBackupsFolder(string path, DataFolder dataFolder) =>
        Path.GetFileName(path) == Path.GetFileName(dataFolder.BackupsFolder) && Directory.Exists(path);

    private static void ClearFolder(DataFolder dataFolder, bool deleteFolder)
    {
        if (deleteFolder)
        {
            Directory.Delete(dataFolder.Path, recursive: true);
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(dataFolder.Path).Where(each => !IsBackupsFolder(each, dataFolder)))
        {
            Directory.Delete(directory, recursive: true);
        }

        foreach (var file in Directory.EnumerateFiles(dataFolder.Path))
        {
            File.Delete(file);
        }
    }

    // Result codes of SQLite.
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    /// <summary>An original in the folders of its hash, as <see cref="OriginalFileStore"/> stores it.</summary>
    [GeneratedRegex("^originals/([0-9a-f]{2})/([0-9a-f]{2})/\\1\\2[0-9a-f]{60}$", RegexOptions.CultureInvariant)]
    private static partial Regex OriginalEntry();

    [GeneratedRegex(@"^keys/[A-Za-z0-9-]+\.xml$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyEntry();
}
