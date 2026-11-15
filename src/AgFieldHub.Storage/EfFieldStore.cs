using System.Runtime.CompilerServices;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfFieldStore(AgFieldHubDbContext db) : IFieldStore
{
    public Task<Field?> FindFieldAsync(Guid userId, Guid externalId, CancellationToken cancellationToken) =>
        db.Fields.SingleOrDefaultAsync(field => field.UserId == userId && field.ExternalId == externalId, cancellationToken);

    public async Task<IReadOnlyList<Field>> ListFieldsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Fields
            .AsNoTracking()
            .Where(field => field.UserId == userId)
            .OrderBy(field => field.Name)
            .ToListAsync(cancellationToken);

    public Task<FieldVersion> GetVersionAsync(Guid versionId, CancellationToken cancellationToken) =>
        db.Versions.AsNoTracking().SingleAsync(version => version.Id == versionId, cancellationToken);

    public Task<bool> OriginalExistsAsync(string hash, CancellationToken cancellationToken) =>
        db.Originals.AnyAsync(original => original.Hash == hash, cancellationToken);

    public async IAsyncEnumerable<(FieldVersion Version, string Format)> GetVersionsWithOriginalAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var query = db.Versions.AsNoTracking()
            .Join(db.Originals.AsNoTracking(), version => version.OriginalHash, original => original.Hash, (version, original) => new { version, original.Format })
            .OrderBy(pair => pair.version.Id)
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken);

        await foreach (var pair in query)
        {
            yield return (pair.version, pair.Format);
        }
    }

    public void Add(Field field) => db.Fields.Add(field);

    public void Add(FieldVersion version) => db.Versions.Add(version);

    public void Add(Original original) => db.Originals.Add(original);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
