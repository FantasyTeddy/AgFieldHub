using AgFieldHub.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

/// <summary>Queries shared by the stores.</summary>
internal static class FieldStoreQueries
{
    /// <summary>The last version of a field created at or before the given time.</summary>
    public static Task<FieldVersion?> VersionAt(
        AgFieldHubDbContext db, Guid fieldId, DateTimeOffset time, CancellationToken cancellationToken) =>
        db.Versions.AsNoTracking()
            .Where(version => version.FieldId == fieldId && version.CreatedAt <= time)
            .OrderByDescending(version => version.Number)
            .FirstOrDefaultAsync(cancellationToken);
}
