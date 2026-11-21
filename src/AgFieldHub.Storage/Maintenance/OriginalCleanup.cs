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
        // Not during a backup, whose database copy may still refer to the files. And not during a write: an upload stores
        // its original's file before the row that records it, and reuses an existing original that it finds.
        using var maintenance = await maintenanceLock.AcquireAsync(cancellationToken);
        using var writing = await writeLock.AcquireAsync(cancellationToken);

        var unreferenced = await db.Originals
            .Where(original => !db.Versions.Any(version => version.OriginalHash == original.Hash)
                && !db.Receipts.Any(receipt => receipt.OriginalHash == original.Hash))
            .Select(original => original.Hash)
            .ToListAsync(cancellationToken);
        foreach (var batch in unreferenced.Chunk(BatchSize))
        {
            await db.Originals.Where(original => batch.Contains(original.Hash)).ExecuteDeleteAsync(cancellationToken);
        }

        // Every file without a row goes: those just released, and those left by a write that failed after storing its file.
        var recorded = (await db.Originals.Select(original => original.Hash).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        if (!Directory.Exists(dataFolder.OriginalsFolder))
        {
            return 0;
        }

        var removed = 0;
        foreach (var path in Directory.EnumerateFiles(dataFolder.OriginalsFolder, "*", SearchOption.AllDirectories).ToList())
        {
            if (!recorded.Contains(Path.GetFileName(path)))
            {
                File.Delete(path);
                removed++;
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(dataFolder.OriginalsFolder, "*", SearchOption.AllDirectories)
            .OrderByDescending(directory => directory.Length).ToList())
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }

        return removed;
    }
}
