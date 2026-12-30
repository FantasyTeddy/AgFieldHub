using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>What people do with farms themselves (FRM-01). Names are given as <see cref="Farm.NormaliseName"/> returns them.</summary>
public sealed class FarmOperations(IFarmStore store, WriteLock writeLock, TimeProvider time)
{
    /// <summary>The farms the user is a member of, in the order in which they joined.</summary>
    public Task<IReadOnlyList<(Farm Farm, FarmRole Role)>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        store.ListAsync(userId, cancellationToken);

    /// <summary>Creates a farm, which the user owns.</summary>
    public async Task<Farm> CreateAsync(Guid userId, string name, CancellationToken cancellationToken)
    {
        using var _ = await writeLock.AcquireAsync(cancellationToken);
        var (farm, owner) = Farm.CreateFor(userId, time.GetUtcNow(), name);
        await store.AddAsync(farm, owner, cancellationToken);
        return farm;
    }

    /// <summary>Renames the farm; false if it does not exist any more.</summary>
    public async Task<bool> RenameAsync(FarmAccess access, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var _ = await writeLock.AcquireAsync(cancellationToken);
        return await store.SetNameAsync(access.FarmId, name, cancellationToken);
    }
}
