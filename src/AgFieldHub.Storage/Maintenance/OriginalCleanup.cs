using AgFieldHub.Core.Operations;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Removes originals that no version or receipt refers to, for example after a field was deleted permanently (DEL-03,
/// ADR-0019, architecture section 6.4). Originals are shared by content, so one is removed only when nothing at all refers
/// to it.
/// </summary>
public sealed class OriginalCleanup(AgFieldHubDbContext db, DataFolder dataFolder, MaintenanceLock maintenanceLock, WriteLock writeLock)
{
    private const int BatchSize = 500;

    /// <summary>Removes unreferenced originals and their files, and returns the number of files removed.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        // Not during a backup, whose database copy may still refer to the files.
        using var maintenance = await maintenanceLock.AcquireAsync(cancellationToken);

        // The folder is listed without the write lock, which would hold up uploads and field pages for the whole listing.
        // Every file found is checked again under the lock before it is deleted.
        var files = Directory.Exists(dataFolder.OriginalsFolder)
            ? Directory.EnumerateFiles(dataFolder.OriginalsFolder, "*", SearchOption.AllDirectories).ToList()
            : [];

        var removed = 0;
        using (await writeLock.AcquireAsync(cancellationToken))
        {
            // Under the write lock: an upload stores its original's file before the row that records it, and reuses an
            // existing original that it finds.
            var unreferenced = await db.Originals
                .Where(original => !db.Versions.Any(version => version.OriginalHash == original.Hash)
                    && !db.Receipts.Any(receipt => receipt.OriginalHash == original.Hash))
                .Select(original => original.Hash)
                .ToListAsync(cancellationToken);
            foreach (var batch in unreferenced.Chunk(BatchSize))
            {
                await db.Originals.Where(original => batch.Contains(original.Hash)).ExecuteDeleteAsync(cancellationToken);
            }

            // Every file without a row goes: those just released, and those left by a write that failed after storing its
            // file. A file stored after the listing above is not among them.
            var recorded = (await db.Originals.Select(original => original.Hash).ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);
            var folders = new HashSet<string>(StringComparer.Ordinal);
            // A temporary file of a write that was running during the listing is gone by now.
            foreach (var path in files.Where(path => !recorded.Contains(Path.GetFileName(path)) && File.Exists(path)))
            {
                File.Delete(path);
                folders.Add(Path.GetDirectoryName(path)!);
                removed++;
            }

            // Folders emptied now go too, deepest first. Under the write lock, as an upload creates the folder of its file.
            foreach (var folder in folders.Concat(folders.Select(folder => Path.GetDirectoryName(folder)!)).Distinct()
                .Where(folder => folder.Length > dataFolder.OriginalsFolder.Length)
                .OrderByDescending(folder => folder.Length))
            {
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    Directory.Delete(folder);
                }
            }
        }

        return removed;
    }
}
