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
    /// The receipts of a field with a notice or an attention entry that is not handled yet, oldest first. Entries that are
    /// moot because their parts were changed again are not filtered out here.
    /// </summary>
    Task<IReadOnlyList<Receipt>> GetReceiptsWithOpenEntriesAsync(Guid fieldId, CancellationToken cancellationToken);

    /// <summary>The last version of a field created at or before the given time.</summary>
    Task<FieldVersion?> FindVersionAtAsync(Guid fieldId, DateTimeOffset time, CancellationToken cancellationToken);

    /// <summary>The format of an original, or null if there is no such original.</summary>
    Task<string?> FindOriginalFormatAsync(string hash, CancellationToken cancellationToken);

    /// <summary>The number of open conflicts of a field.</summary>
    Task<int> CountOpenConflictsAsync(Guid fieldId, CancellationToken cancellationToken);
}

/// <summary>A field with its current state, as shown in lists and on maps.</summary>
public sealed record FieldOverview(Field Field, FieldState State, DateTimeOffset LastChangedAt, int OpenConflicts);
