using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Reads fields for the web interface. It never changes data.</summary>
public interface IFieldReadStore
{
    /// <summary>The farm's fields that are not in the trash, each with its current state.</summary>
    Task<IReadOnlyList<FieldOverview>> ListFieldsAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>A field of the farm, by its internal id, or null if the farm has no such field.</summary>
    Task<Field?> FindFieldAsync(Guid farmId, Guid fieldId, CancellationToken cancellationToken);

    /// <summary>All versions of a field, oldest first.</summary>
    Task<IReadOnlyList<FieldVersion>> GetVersionsAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>The versions of a field with the given ids; ids of other fields' versions are left out.</summary>
    Task<IReadOnlyDictionary<Guid, FieldVersion>> GetVersionsAsync(
        Guid fieldId, IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken);

    /// <summary>A version of a field, or null if the field has no such version.</summary>
    Task<FieldVersion?> FindVersionAsync(Guid fieldId, Guid versionId, CancellationToken cancellationToken);

    /// <summary>
    /// The open conflicts of the farm's fields that are not in the trash, newest first, with the field's name and the devices
    /// that created the two variants (null: the web interface).
    /// </summary>
    Task<IReadOnlyList<(Conflict Conflict, string FieldName, Guid? UploadDeviceId, Guid? OtherDeviceId)>> ListOpenConflictsAsync(
        Guid farmId, CancellationToken cancellationToken);

    /// <summary>The open conflicts of a field, oldest first.</summary>
    Task<IReadOnlyList<Conflict>> GetOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>
    /// The receipts of a field with a notice or an attention entry that is still open, oldest first. Entries whose parts were
    /// all changed again are closed when that happens, so they are not included.
    /// </summary>
    Task<IReadOnlyList<Receipt>> GetReceiptsWithOpenEntriesAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>The format of an original, or null if there is no such original.</summary>
    Task<string?> FindOriginalFormatAsync(string hash, CancellationToken cancellationToken);

    /// <summary>
    /// The farm's fields in the trash, each with its current state and who moved it there in the web interface, most recently
    /// deleted first.
    /// </summary>
    Task<IReadOnlyList<(Field Field, FieldState State, Guid? TrashedByUserId)>> ListTrashAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>The activity entries of a field of the given kinds, oldest first.</summary>
    Task<IReadOnlyList<Activity>> GetActivitiesAsync(
        Guid fieldId, IReadOnlyCollection<ActivityKind> kinds, CancellationToken cancellationToken);

    /// <summary>
    /// For each of the farm's fields outside the trash with open notices or attention entries: the field's name and how many
    /// of each are open (CON-06, UI-02).
    /// </summary>
    Task<IReadOnlyList<OpenEntryCount>> CountOpenEntriesAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>
    /// The farm's most recent activity entries, newest first, with the field's name and the version's number.
    /// </summary>
    Task<IReadOnlyList<ActivityEntry>> ListRecentActivityAsync(Guid farmId, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// The fields a device changed most recently, each with the last thing the device did to it, newest first. Of an upload
    /// that caused a conflict, this is the conflict.
    /// </summary>
    Task<IReadOnlyList<ActivityEntry>> ListLastChangesAsync(Guid farmId, Guid deviceId, int limit, CancellationToken cancellationToken);

    /// <summary>The farm's fields outside the trash, each with its name and current version; cheap, for counts and caches.</summary>
    Task<IReadOnlyList<FieldStamp>> ListFieldStampsAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>The pairs of fields the user marked as not the same field.</summary>
    Task<IReadOnlyList<DismissedDuplicate>> ListDismissedDuplicatesAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>The number of open conflicts of a field.</summary>
    Task<int> CountOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken);
}

/// <summary>A field outside the trash, with its name and current version.</summary>
public sealed record FieldStamp(Guid FieldId, string Name, Guid CurrentVersionId);

/// <summary>The open notices and attention entries of a field (CON-06).</summary>
public sealed record OpenEntryCount(Guid FieldId, string FieldName, int Notices, int AttentionEntries);

/// <summary>An activity entry with the name of its field and the number of its version, if it has one.</summary>
public sealed record ActivityEntry(Activity Activity, string FieldName, int? VersionNumber);

/// <summary>A field with its current state, as shown in lists and on maps.</summary>
public sealed record FieldOverview(Field Field, FieldState State, DateTimeOffset LastChangedAt, int OpenConflicts);
