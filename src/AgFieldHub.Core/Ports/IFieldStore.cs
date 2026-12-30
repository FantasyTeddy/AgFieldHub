using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores fields, their versions and the records of originals.</summary>
public interface IFieldStore
{
    Task<Field?> FindFieldAsync(Guid farmId, Guid externalId, CancellationToken cancellationToken);

    /// <summary>The farm's fields that are not in the trash.</summary>
    Task<IReadOnlyList<Field>> ListFieldsAsync(Guid farmId, CancellationToken cancellationToken);

    Task<FieldVersion> GetVersionAsync(Guid versionId, CancellationToken cancellationToken);

    /// <summary>A conflict of a field, tracked for changes, or null if the field has no such conflict.</summary>
    Task<Conflict?> FindConflictAsync(Guid fieldId, Guid conflictId, CancellationToken cancellationToken);

    /// <summary>A field of the farm by its internal id, tracked for changes, or null if the farm has no such field.</summary>
    Task<Field?> FindFieldByIdAsync(Guid farmId, Guid fieldId, CancellationToken cancellationToken);

    /// <summary>The versions with the given ids, by id.</summary>
    Task<IReadOnlyDictionary<Guid, FieldVersion>> GetVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the device still exists with a valid key, and its farm still syncs (FRM-01, FRM-08). A request waits for other writes
    /// after its key was checked, and the device can be deleted, its key revoked or the farm locked meanwhile.
    /// </summary>
    Task<bool> IsDeviceValidAsync(Guid deviceId, CancellationToken cancellationToken);

    Task<bool> OriginalExistsAsync(string hash, CancellationToken cancellationToken);

    /// <summary>The format of an original, or null if there is no such original.</summary>
    Task<string?> FindOriginalFormatAsync(string hash, CancellationToken cancellationToken);

    /// <summary>Receipts of a field with the given ids, tracked for changes; ids of other fields' receipts are left out.</summary>
    Task<IReadOnlyList<Receipt>> GetReceiptsAsync(
        Guid fieldId, IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a field permanently, with its versions, receipts, conflicts, device bases and activity entries (DEL-03,
    /// architecture section 3.6). Original files stay until the file cleanup removes those no longer referred to.
    /// </summary>
    Task DeleteFieldPermanentlyAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>The farm's fields in the trash, tracked for changes.</summary>
    Task<IReadOnlyList<Field>> ListTrashedFieldsAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>The receipts of a field with a notice or an attention entry that is still open, tracked for changes.</summary>
    Task<IReadOnlyList<Receipt>> GetReceiptsWithOpenEntriesAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>
    /// All versions, ordered by field and number, each with the format of its original if it has one.
    /// </summary>
    IAsyncEnumerable<(FieldVersion Version, string? Format)> GetAllVersionsAsync(CancellationToken cancellationToken);

    Task<DeviceBase?> FindDeviceBaseAsync(Guid deviceId, Guid fieldId, CancellationToken cancellationToken);


    void Add(Field field);

    void Add(FieldVersion version);

    void Add(Original original);

    void Add(DeviceBase deviceBase);

    void Add(Conflict conflict);

    void Add(Receipt receipt);

    void Add(Activity activity);

    void Add(DismissedDuplicate dismissed);

    /// <summary>Removes the dismissal of a pair of fields, if there is one.</summary>
    Task RemoveDismissedDuplicateAsync(Guid fieldId, Guid otherFieldId, CancellationToken cancellationToken);

    /// <summary>
    /// Starts a transaction. Everything read and saved until it is committed belongs to it (ADR-0016). Disposing it without
    /// committing discards all changes saved within it.
    /// </summary>
    Task<IStoreTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="BeginTransactionAsync"/>, but committing does not wait until the changes are on the disk: a power loss
    /// within the next seconds can undo them. Never for data that a client or user was told is saved.
    /// </summary>
    Task<IStoreTransaction> BeginQuickTransactionAsync(CancellationToken cancellationToken);

    /// <summary>Saves all changes. Within a transaction, they become permanent only when it is committed.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>A database transaction of a write operation.</summary>
public interface IStoreTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}
