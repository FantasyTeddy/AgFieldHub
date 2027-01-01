using System.Runtime.CompilerServices;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AgFieldHub.Storage;

public sealed class EfFieldStore(AgFieldHubDbContext db) : IFieldStore
{
    public Task<Field?> FindFieldAsync(Guid farmId, Guid externalId, CancellationToken cancellationToken) =>
        db.Fields.SingleOrDefaultAsync(field => field.FarmId == farmId && field.ExternalId == externalId, cancellationToken);

    public Task<bool> IsDeviceValidAsync(Guid deviceId, CancellationToken cancellationToken) =>
        db.Devices.AnyAsync(
            device => device.Id == deviceId && device.RevokedAt == null
                && db.Farms.Any(farm => farm.Id == device.FarmId && farm.DeletionDueAt == null)
                && db.FarmMembers.Any(member => member.FarmId == device.FarmId
                    && db.Users.Any(user => user.Id == member.UserId && user.DisabledAt == null && user.DeletionDueAt == null)),
            cancellationToken);

    public Task<string?> FindOriginalFormatAsync(string hash, CancellationToken cancellationToken) =>
        db.Originals.Where(original => original.Hash == hash).Select(original => original.Format).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Receipt>> GetReceiptsAsync(
        Guid fieldId, IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken) =>
        await db.Receipts.Where(receipt => receipt.FieldId == fieldId && receiptIds.Contains(receipt.Id)).ToListAsync(cancellationToken);

    public void Add(DismissedDuplicate dismissed) => db.DismissedDuplicates.Add(dismissed);

    public Task RemoveDismissedDuplicateAsync(Guid fieldId, Guid otherFieldId, CancellationToken cancellationToken) =>
        db.DismissedDuplicates.Where(row => row.FieldId == fieldId && row.OtherFieldId == otherFieldId).ExecuteDeleteAsync(cancellationToken);

    public async Task DeleteFieldPermanentlyAsync(Guid fieldId, CancellationToken cancellationToken)
    {
        // In the order of the references, so that no row refers to one that is already gone; the caller's transaction makes
        // it one step. Versions refer to each other only by PredecessorId, which has no foreign key.
        await KeepImportActivityAsync(fieldId, cancellationToken);
        await db.Activities.Where(activity => activity.FieldId == fieldId).ExecuteDeleteAsync(cancellationToken);
        await db.DismissedDuplicates.Where(row => row.FieldId == fieldId || row.OtherFieldId == fieldId).ExecuteDeleteAsync(cancellationToken);
        await db.Conflicts.Where(conflict => conflict.FieldId == fieldId).ExecuteDeleteAsync(cancellationToken);
        await db.Receipts.Where(receipt => receipt.FieldId == fieldId).ExecuteDeleteAsync(cancellationToken);
        await db.Versions.Where(version => version.FieldId == fieldId).ExecuteDeleteAsync(cancellationToken);

        // The database deletes the device bases, which are in two tables, with the field.
        await db.Fields.Where(field => field.Id == fieldId).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// An import has one activity for all its fields, which refers to the first one. If that one is deleted, it refers to another.
    /// </summary>
    private async Task KeepImportActivityAsync(Guid fieldId, CancellationToken cancellationToken)
    {
        var import = await db.Activities.AsNoTracking()
            .Where(activity => activity.FieldId == fieldId && activity.Kind == ActivityKind.Import)
            .Join(db.Versions, activity => activity.VersionId, version => version.Id, (activity, version) => new
            {
                activity.Id,
                activity.Time,
                activity.FarmId,
                version.OriginalHash,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (import is null)
        {
            return;
        }

        var other = await db.Versions.AsNoTracking()
            .Where(version => version.Kind == VersionKind.Import && version.CreatedAt == import.Time && version.FieldId != fieldId
                && version.OriginalHash == import.OriginalHash
                && db.Fields.Any(field => field.Id == version.FieldId && field.FarmId == import.FarmId))
            .OrderBy(version => version.Id)
            .Select(version => new { version.Id, version.FieldId })
            .FirstOrDefaultAsync(cancellationToken);
        if (other is not null)
        {
            await db.Activities.Where(activity => activity.Id == import.Id).ExecuteUpdateAsync(
                activity => activity.SetProperty(a => a.FieldId, other.FieldId).SetProperty(a => a.VersionId, other.Id), cancellationToken);
        }
    }

    public async Task<IReadOnlyList<Field>> ListTrashedFieldsAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.Fields.Where(field => field.FarmId == farmId && field.TrashedAt != null).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Receipt>> GetReceiptsWithOpenEntriesAsync(Guid fieldId, CancellationToken cancellationToken) =>
        await FieldStoreQueries.WithOpenEntries(db.Receipts, fieldId).ToListAsync(cancellationToken);

    public Task<Conflict?> FindConflictAsync(Guid fieldId, Guid conflictId, CancellationToken cancellationToken) =>
        db.Conflicts.SingleOrDefaultAsync(conflict => conflict.Id == conflictId && conflict.FieldId == fieldId, cancellationToken);

    public Task<Field?> FindFieldByIdAsync(Guid farmId, Guid fieldId, CancellationToken cancellationToken) =>
        db.Fields.SingleOrDefaultAsync(field => field.Id == fieldId && field.FarmId == farmId, cancellationToken);

    public async Task<IReadOnlyList<Field>> ListFieldsAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.Fields
            .AsNoTracking()
            .Where(field => field.FarmId == farmId && field.TrashedAt == null)
            .OrderBy(field => field.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, FieldVersion>> GetVersionsAsync(
        IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken) =>
        versionIds.Count == 0
            ? new Dictionary<Guid, FieldVersion>()
            : await db.Versions.AsNoTracking().Where(version => versionIds.Contains(version.Id)).ToDictionaryAsync(version => version.Id, cancellationToken);

    public Task<FieldVersion> GetVersionAsync(Guid versionId, CancellationToken cancellationToken) =>
        db.Versions.AsNoTracking().SingleAsync(version => version.Id == versionId, cancellationToken);

    public Task<bool> OriginalExistsAsync(string hash, CancellationToken cancellationToken) =>
        db.Originals.AnyAsync(original => original.Hash == hash, cancellationToken);

    public async IAsyncEnumerable<(FieldVersion Version, string? Format)> GetAllVersionsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var query = db.Versions.AsNoTracking()
            .GroupJoin(
                db.Originals.AsNoTracking(),
                version => version.OriginalHash,
                original => original.Hash,
                (version, originals) => new { version, originals })
            .SelectMany(pair => pair.originals.DefaultIfEmpty(), (pair, original) => new { pair.version, Format = original == null ? null : original.Format })
            .OrderBy(pair => pair.version.FieldId)
            .ThenBy(pair => pair.version.Number)
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken);

        await foreach (var pair in query)
        {
            yield return (pair.version, pair.Format);
        }
    }

    public Task<DeviceBase?> FindDeviceBaseAsync(Guid deviceId, Guid fieldId, CancellationToken cancellationToken) =>
        db.DeviceBases.SingleOrDefaultAsync(b => b.DeviceId == deviceId && b.FieldId == fieldId, cancellationToken);

    public void Add(Field field) => db.Fields.Add(field);

    public void Add(FieldVersion version) => db.Versions.Add(version);

    public void Add(Original original) => db.Originals.Add(original);

    public void Add(DeviceBase deviceBase) => db.DeviceBases.Add(deviceBase);

    public void Add(Conflict conflict) => db.Conflicts.Add(conflict);

    public void Add(Receipt receipt) => db.Receipts.Add(receipt);

    public void Add(Activity activity) => db.Activities.Add(activity);

    public async Task<IStoreTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        new EfStoreTransaction(await db.Database.BeginTransactionAsync(cancellationToken));

    public async Task<IStoreTransaction> BeginQuickTransactionAsync(CancellationToken cancellationToken)
    {
        await ConnectionSettings.OpenForQuickWriteAsync(db, cancellationToken);
        try
        {
            return new EfStoreTransaction(await db.Database.BeginTransactionAsync(cancellationToken), opened: db);
        }
        catch
        {
            await db.Database.CloseConnectionAsync();
            throw;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private sealed class EfStoreTransaction(IDbContextTransaction transaction, AgFieldHubDbContext? opened = null) : IStoreTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            if (opened is not null)
            {
                await opened.Database.CloseConnectionAsync();
            }
        }
    }
}
