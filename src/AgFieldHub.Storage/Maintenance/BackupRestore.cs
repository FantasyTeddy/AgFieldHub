using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgFieldHub.Storage.Maintenance;

/// <summary>A backup that cannot be restored, with a message for the operator.</summary>
public sealed class BackupRestoreException(string message) : Exception(message);

/// <summary>Unpacks a backup into an empty data folder (OPS-04, architecture section 6.4).</summary>
public static partial class BackupRestore
{
    /// <summary>
    /// Restores the backup file into the data folder, which must be empty or missing. A backup of a newer AgFieldHub is
    /// refused, recognised by a database migration that is not among <paramref name="knownMigrations"/>, the migrations of
    /// this AgFieldHub. A backup of an older one is restored as it is and migrated on the next start (OPS-05).
    /// </summary>
    public static async Task<BackupDescription> RestoreAsync(
        string backupFile, DataFolder dataFolder, IReadOnlyCollection<string> knownMigrations, CancellationToken cancellationToken)
    {
        if (Directory.Exists(dataFolder.Path) && Directory.EnumerateFileSystemEntries(dataFolder.Path).Any())
        {
            throw new BackupRestoreException(
                $"The data folder {dataFolder.Path} is not empty. A backup is restored only into an empty data folder.");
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

            var createdFolder = !Directory.Exists(dataFolder.Path);
            try
            {
                dataFolder.Create();
                foreach (var entry in zip.Entries.Where(entry => entry.FullName != BackupFile.DescriptionEntry))
                {
                    var path = Path.Combine(dataFolder.Path, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await entry.ExtractToFileAsync(path, overwrite: false, cancellationToken);
                }
            }
            catch
            {
                // Nothing was in the data folder before, so everything in it now came from this restore.
                ClearFolder(dataFolder.Path, createdFolder);
                throw;
            }

            return description;
        }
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

    private static void ClearFolder(string path, bool deleteFolder)
    {
        if (deleteFolder)
        {
            Directory.Delete(path, recursive: true);
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(path))
        {
            Directory.Delete(directory, recursive: true);
        }

        foreach (var file in Directory.EnumerateFiles(path))
        {
            File.Delete(file);
        }
    }

    [GeneratedRegex("^originals/[0-9a-f]{2}/[0-9a-f]{2}/[0-9a-f]{4,}$", RegexOptions.CultureInvariant)]
    private static partial Regex OriginalEntry();

    [GeneratedRegex(@"^keys/[A-Za-z0-9-]+\.xml$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyEntry();
}
