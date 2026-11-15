using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores fields, their versions and the records of originals.</summary>
public interface IFieldStore
{
    Task<Field?> FindFieldAsync(Guid userId, Guid externalId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Field>> ListFieldsAsync(Guid userId, CancellationToken cancellationToken);

    Task<FieldVersion> GetVersionAsync(Guid versionId, CancellationToken cancellationToken);

    Task<bool> OriginalExistsAsync(string hash, CancellationToken cancellationToken);

    /// <summary>All versions that have an original, each with the format of its original.</summary>
    IAsyncEnumerable<(FieldVersion Version, string Format)> GetVersionsWithOriginalAsync(CancellationToken cancellationToken);

    void Add(Field field);

    void Add(FieldVersion version);

    void Add(Original original);

    /// <summary>Saves all changes in one transaction.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
