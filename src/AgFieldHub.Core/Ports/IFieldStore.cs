using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores fields, their versions and the records of originals.</summary>
public interface IFieldStore
{
    Task<Field?> FindFieldAsync(Guid userId, Guid externalId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Field>> ListFieldsAsync(Guid userId, CancellationToken cancellationToken);

    Task<FieldVersion> GetVersionAsync(Guid versionId, CancellationToken cancellationToken);

    Task<bool> OriginalExistsAsync(string hash, CancellationToken cancellationToken);

    void Add(Field field);

    void Add(FieldVersion version);

    void Add(Original original);

    /// <summary>Saves all changes in one transaction.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
