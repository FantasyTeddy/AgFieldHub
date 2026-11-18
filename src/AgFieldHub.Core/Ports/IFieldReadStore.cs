using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Reads fields for the web interface. It never changes data.</summary>
public interface IFieldReadStore
{
    /// <summary>The user's fields that are not in the trash, each with its current state.</summary>
    Task<IReadOnlyList<FieldOverview>> ListFieldsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>A field of the user, by its internal id, or null if the user has no such field.</summary>
    Task<Field?> FindFieldAsync(Guid userId, Guid fieldId, CancellationToken cancellationToken);

    /// <summary>All versions of a field, oldest first.</summary>
    Task<IReadOnlyList<FieldVersion>> GetVersionsAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>The versions of a field with the given ids; ids of other fields' versions are left out.</summary>
    Task<IReadOnlyDictionary<Guid, FieldVersion>> GetVersionsAsync(
        Guid fieldId, IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken);

    /// <summary>A version of a field, or null if the field has no such version.</summary>
    Task<FieldVersion?> FindVersionAsync(Guid fieldId, Guid versionId, CancellationToken cancellationToken);

    /// <summary>The open conflicts of the user's fields that are not in the trash, newest first, with the field's name.</summary>
    Task<IReadOnlyList<(Conflict Conflict, string FieldName)>> ListOpenConflictsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The open conflicts of a field, oldest first.</summary>
    Task<IReadOnlyList<Conflict>> GetOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>
    /// The receipts of a field with a notice or an attention entry that is still open, oldest first. Entries whose parts were
    /// all changed again are closed when that happens, so they are not included.
    /// </summary>
    Task<IReadOnlyList<Receipt>> GetReceiptsWithOpenEntriesAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>The format of an original, or null if there is no such original.</summary>
    Task<string?> FindOriginalFormatAsync(string hash, CancellationToken cancellationToken);

    /// <summary>The user's fields in the trash, each with its current state, most recently deleted first.</summary>
    Task<IReadOnlyList<(Field Field, FieldState State)>> ListTrashAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The activity entries of a field of the given kinds, oldest first.</summary>
    Task<IReadOnlyList<Activity>> GetActivitiesAsync(
        Guid fieldId, IReadOnlyCollection<ActivityKind> kinds, CancellationToken cancellationToken);

    /// <summary>The number of open conflicts of a field.</summary>
    Task<int> CountOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken);
}

/// <summary>A field with its current state, as shown in lists and on maps.</summary>
public sealed record FieldOverview(Field Field, FieldState State, DateTimeOffset LastChangedAt, int OpenConflicts);
