using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfFieldReadStore(AgFieldHubDbContext db) : IFieldReadStore
{
    public async Task<IReadOnlyList<FieldOverview>> ListFieldsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await db.Fields.AsNoTracking()
            .Where(field => field.UserId == userId && field.TrashedAt == null)
            .Join(
                db.Versions.AsNoTracking(),
                field => field.CurrentVersionId,
                version => version.Id,
                (field, version) => new { Field = field, version.State, version.CreatedAt })
            .ToListAsync(cancellationToken);

        var fieldIds = rows.Select(row => row.Field.Id).ToList();
        var conflicts = await db.Conflicts.AsNoTracking()
            .Where(conflict => conflict.ResolutionVersionId == null && fieldIds.Contains(conflict.FieldId))
            .GroupBy(conflict => conflict.FieldId)
            .Select(group => new { FieldId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.FieldId, group => group.Count, cancellationToken);

        return [.. rows
            .OrderBy(row => row.State.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(row => new FieldOverview(row.Field, row.State, row.CreatedAt, conflicts.GetValueOrDefault(row.Field.Id)))];
    }

    public Task<Field?> FindFieldAsync(Guid userId, Guid fieldId, CancellationToken cancellationToken) =>
        db.Fields.AsNoTracking().SingleOrDefaultAsync(field => field.Id == fieldId && field.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<FieldVersion>> GetVersionsAsync(Guid fieldId, CancellationToken cancellationToken) =>
        await db.Versions.AsNoTracking()
            .Where(version => version.FieldId == fieldId)
            .OrderBy(version => version.Number)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, FieldVersion>> GetVersionsAsync(
        Guid fieldId, IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken) =>
        await db.Versions.AsNoTracking()
            .Where(version => version.FieldId == fieldId && versionIds.Contains(version.Id))
            .ToDictionaryAsync(version => version.Id, cancellationToken);

    public Task<FieldVersion?> FindVersionAsync(Guid fieldId, Guid versionId, CancellationToken cancellationToken) =>
        db.Versions.AsNoTracking().SingleOrDefaultAsync(version => version.Id == versionId && version.FieldId == fieldId, cancellationToken);

    public async Task<IReadOnlyList<(Conflict Conflict, string FieldName)>> ListOpenConflictsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var rows = await db.Conflicts.AsNoTracking()
            .Where(conflict => conflict.ResolutionVersionId == null)
            .Join(
                db.Fields.AsNoTracking().Where(field => field.UserId == userId && field.TrashedAt == null),
                conflict => conflict.FieldId,
                field => field.Id,
                (conflict, field) => new { Conflict = conflict, field.Name })
            .ToListAsync(cancellationToken);
        return [.. rows.OrderByDescending(row => row.Conflict.CreatedAt).Select(row => (row.Conflict, row.Name))];
    }

    public async Task<IReadOnlyList<Conflict>> GetOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken) =>
        (await db.Conflicts.AsNoTracking()
            .Where(conflict => conflict.FieldId == fieldId && conflict.ResolutionVersionId == null)
            .ToListAsync(cancellationToken))
        .OrderBy(conflict => conflict.CreatedAt)
        .ToList();

    public async Task<IReadOnlyList<Receipt>> GetReceiptsWithOpenEntriesAsync(Guid fieldId, CancellationToken cancellationToken)
    {
        // The parts are stored as JSON; the empty list is compared through the same conversion. Handled entries have a
        // handling.
        IReadOnlyList<string> none = [];
        var receipts = await db.Receipts.AsNoTracking()
            .Where(receipt => receipt.FieldId == fieldId)
            .Where(receipt => (receipt.NoticeParts != none && receipt.NoticeHandling == null)
                || (receipt.AttentionParts != none && receipt.AttentionHandling == null))
            .ToListAsync(cancellationToken);
        return [.. receipts.OrderBy(receipt => receipt.ReceivedAt)];
    }

    public Task<FieldVersion?> FindVersionAtAsync(Guid fieldId, DateTimeOffset time, CancellationToken cancellationToken) =>
        FieldStoreQueries.VersionAt(db, fieldId, time, cancellationToken);

    public Task<string?> FindOriginalFormatAsync(string hash, CancellationToken cancellationToken) =>
        db.Originals.AsNoTracking().Where(original => original.Hash == hash).Select(original => original.Format).SingleOrDefaultAsync(cancellationToken);

    public Task<int> CountOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken) =>
        db.Conflicts.CountAsync(conflict => conflict.FieldId == fieldId && conflict.ResolutionVersionId == null, cancellationToken);
}
