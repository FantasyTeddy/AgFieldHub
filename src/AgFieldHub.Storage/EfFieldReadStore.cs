using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfFieldReadStore(AgFieldHubDbContext db) : IFieldReadStore
{
    public async Task<IReadOnlyList<FieldOverview>> ListFieldsAsync(Guid farmId, CancellationToken cancellationToken)
    {
        var rows = await db.Fields.AsNoTracking()
            .Where(field => field.FarmId == farmId && field.TrashedAt == null)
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

    public Task<Field?> FindFieldAsync(Guid farmId, Guid fieldId, CancellationToken cancellationToken) =>
        db.Fields.AsNoTracking().SingleOrDefaultAsync(field => field.Id == fieldId && field.FarmId == farmId, cancellationToken);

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

    public async Task<IReadOnlyList<(Conflict Conflict, string FieldName, Guid? UploadDeviceId, Guid? OtherDeviceId)>> ListOpenConflictsAsync(
        Guid farmId, CancellationToken cancellationToken)
    {
        var rows = await db.Conflicts.AsNoTracking()
            .Where(conflict => conflict.ResolutionVersionId == null)
            .Join(
                db.Fields.AsNoTracking().Where(field => field.FarmId == farmId && field.TrashedAt == null),
                conflict => conflict.FieldId,
                field => field.Id,
                (conflict, field) => new { Conflict = conflict, field.Name })
            .Join(
                db.Versions.AsNoTracking(),
                row => row.Conflict.VersionId,
                version => version.Id,
                (row, upload) => new { row.Conflict, row.Name, UploadDeviceId = upload.DeviceId })
            .Join(
                db.Versions.AsNoTracking(),
                row => row.Conflict.OtherVersionId,
                version => version.Id,
                (row, other) => new { row.Conflict, row.Name, row.UploadDeviceId, OtherDeviceId = other.DeviceId })
            .ToListAsync(cancellationToken);
        return [.. rows
            .OrderByDescending(row => row.Conflict.CreatedAt)
            .Select(row => (row.Conflict, row.Name, row.UploadDeviceId, row.OtherDeviceId))];
    }

    public async Task<IReadOnlyList<Conflict>> GetOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken) =>
        (await db.Conflicts.AsNoTracking()
            .Where(conflict => conflict.FieldId == fieldId && conflict.ResolutionVersionId == null)
            .ToListAsync(cancellationToken))
        .OrderBy(conflict => conflict.CreatedAt)
        .ToList();

    public async Task<IReadOnlyList<Receipt>> GetReceiptsWithOpenEntriesAsync(Guid fieldId, CancellationToken cancellationToken) =>
        await FieldStoreQueries.WithOpenEntries(db.Receipts.AsNoTracking(), fieldId)
            .OrderBy(receipt => receipt.ReceivedAt)
            .ToListAsync(cancellationToken);

    public Task<string?> FindOriginalFormatAsync(string hash, CancellationToken cancellationToken) =>
        db.Originals.AsNoTracking().Where(original => original.Hash == hash).Select(original => original.Format).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<(Field Field, FieldState State, Guid? TrashedByUserId)>> ListTrashAsync(Guid farmId, CancellationToken cancellationToken)
    {
        var rows = await db.Fields.AsNoTracking()
            .Where(field => field.FarmId == farmId && field.TrashedAt != null)
            .Join(db.Versions.AsNoTracking(), field => field.CurrentVersionId, version => version.Id, (field, version) => new
            {
                field,
                version.State,
                // Recorded together with the deletion.
                UserId = db.Activities
                    .Where(activity => activity.FieldId == field.Id && activity.Kind == ActivityKind.Deletion
                        && activity.Time == field.TrashedAt && activity.DeviceId == field.TrashedByDeviceId)
                    .Select(activity => activity.UserId)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return [.. rows.OrderByDescending(row => row.field.TrashedAt).Select(row => (row.field, row.State, row.UserId))];
    }

    public async Task<IReadOnlyList<Activity>> GetActivitiesAsync(
        Guid fieldId, IReadOnlyCollection<ActivityKind> kinds, CancellationToken cancellationToken) =>
        [.. (await db.Activities.AsNoTracking()
            .Where(activity => activity.FieldId == fieldId && kinds.Contains(activity.Kind))
            .ToListAsync(cancellationToken))
            .OrderBy(activity => activity.Time)];

    public async Task<IReadOnlyList<OpenEntryCount>> CountOpenEntriesAsync(Guid farmId, CancellationToken cancellationToken)
    {
        var rows = await db.Receipts.AsNoTracking()
            .Where(receipt => receipt.HasOpenEntries)
            .Join(
                db.Fields.AsNoTracking().Where(field => field.FarmId == farmId && field.TrashedAt == null),
                receipt => receipt.FieldId,
                field => field.Id,
                (receipt, field) => new { receipt, field.Name })
            .ToListAsync(cancellationToken);
        return [.. rows
            .GroupBy(row => (row.receipt.FieldId, row.Name))
            .Select(group => new OpenEntryCount(
                group.Key.FieldId,
                group.Key.Name,
                group.Count(row => row.receipt.NoticeParts.Count > 0 && row.receipt.NoticeHandling is null),
                group.Count(row => row.receipt.AttentionParts.Count > 0 && row.receipt.AttentionHandling is null)))
            .OrderBy(count => count.FieldName, StringComparer.CurrentCulture)];
    }

    public async Task<IReadOnlyList<ActivityEntry>> ListRecentActivityAsync(
        Guid farmId, int limit, CancellationToken cancellationToken) =>
        await ListEntriesAsync(
            db.Activities.AsNoTracking()
                .Where(activity => activity.FarmId == farmId)
                .OrderByDescending(activity => activity.Time)
                .ThenByDescending(activity => activity.Id)
                .Take(limit),
            cancellationToken);

    public async Task<IReadOnlyList<ActivityEntry>> ListLastChangesAsync(
        Guid farmId, Guid deviceId, int limit, CancellationToken cancellationToken)
    {
        var ofDevice = db.Activities.AsNoTracking().Where(activity => activity.FarmId == farmId && activity.DeviceId == deviceId);
        var last = ofDevice
            .GroupBy(activity => activity.FieldId)
            .Select(group => new { FieldId = group.Key, Time = group.Max(activity => activity.Time) })
            .OrderByDescending(row => row.Time)
            .ThenBy(row => row.FieldId)
            .Take(limit);
        var entries = await ListEntriesAsync(
            ofDevice.Join(last, activity => new { activity.FieldId, activity.Time }, row => row, (activity, row) => activity),
            cancellationToken);
        // An upload and its conflict have the same time.
        return [.. entries
            .GroupBy(entry => entry.Activity.FieldId)
            .Select(group => group.FirstOrDefault(entry => entry.Activity.Kind == ActivityKind.Conflict) ?? group.First())];
    }

    /// <summary>The activities with the names of their fields and the numbers of their versions, newest first.</summary>
    private async Task<IReadOnlyList<ActivityEntry>> ListEntriesAsync(IQueryable<Activity> activities, CancellationToken cancellationToken)
    {
        var rows = await activities
            .Join(db.Fields.AsNoTracking(), activity => activity.FieldId, field => field.Id, (activity, field) => new { activity, field.Name })
            .GroupJoin(
                db.Versions.AsNoTracking(),
                row => row.activity.VersionId,
                version => version.Id,
                (row, versions) => new { row.activity, row.Name, versions })
            .SelectMany(
                row => row.versions.DefaultIfEmpty(),
                (row, version) => new { row.activity, row.Name, Number = version == null ? (int?)null : version.Number })
            .ToListAsync(cancellationToken);
        return [.. rows
            .OrderByDescending(row => row.activity.Time)
            .ThenByDescending(row => row.activity.Id)
            .Select(row => new ActivityEntry(row.activity, row.Name, row.Number))];
    }

    public async Task<IReadOnlyList<FieldStamp>> ListFieldStampsAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.Fields.AsNoTracking()
            .Where(field => field.FarmId == farmId && field.TrashedAt == null)
            .Select(field => new FieldStamp(field.Id, field.Name, field.CurrentVersionId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DismissedDuplicate>> ListDismissedDuplicatesAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.DismissedDuplicates.AsNoTracking().Where(row => row.FarmId == farmId).ToListAsync(cancellationToken);

    public Task<int> CountOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken) =>
        db.Conflicts.CountAsync(conflict => conflict.FieldId == fieldId && conflict.ResolutionVersionId == null, cancellationToken);
}
