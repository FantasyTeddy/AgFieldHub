using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Deleting a farm (FRM-08): an owner locks it at once, and it is deleted for good after <see cref="AccountDeletion.Period"/>. Until
/// then, any owner can cancel it.
/// </summary>
public sealed class FarmDeletion(IFarmStore store, WriteLock writeLock, TimeProvider time)
{
    /// <summary>Locks the farm and schedules its deletion. Does nothing if it is to be deleted already.</summary>
    public async Task<FarmDeletionOutcome> ScheduleAsync(FarmAccess access, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await FindOwnedAsync(access, cancellationToken) is not { } farm)
        {
            return new FarmDeletionOutcome(FarmDeletionResult.OwnerRequired);
        }

        if (farm.DeletionDueAt is { } earlier)
        {
            return new FarmDeletionOutcome(FarmDeletionResult.Unchanged, farm, earlier);
        }

        var dueAt = time.GetUtcNow() + AccountDeletion.Period;
        await store.ScheduleDeletionAsync(farm.Id, dueAt, access.UserId, cancellationToken);
        return new FarmDeletionOutcome(FarmDeletionResult.Changed, farm, dueAt);
    }

    /// <summary>Cancels the deletion: the farm and everything in it are as before.</summary>
    public async Task<FarmDeletionOutcome> CancelAsync(FarmAccess access, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await FindOwnedAsync(access, cancellationToken) is not { } farm)
        {
            return new FarmDeletionOutcome(FarmDeletionResult.OwnerRequired);
        }

        if (farm.DeletionDueAt is null)
        {
            return new FarmDeletionOutcome(FarmDeletionResult.Unchanged, farm);
        }

        await store.CancelDeletionAsync(farm.Id, cancellationToken);
        return new FarmDeletionOutcome(FarmDeletionResult.Changed, farm);
    }

    /// <summary>Deletes the farms whose period has passed: part of the daily run, as for accounts.</summary>
    public Task<DeletionRun> DeleteDueAsync(CancellationToken cancellationToken) =>
        DeletionRun.RunAsync(store.ListDueForDeletionAsync, store.DeleteAsync, writeLock, time, cancellationToken);

    /// <summary>The farm, checked again under the write lock: someone who has just lost the role can no longer use it.</summary>
    private async Task<Farm?> FindOwnedAsync(FarmAccess access, CancellationToken cancellationToken) =>
        await store.FindAccessAsync(access.FarmId, access.UserId, cancellationToken) is { Role: FarmRole.Owner }
            ? await store.FindAsync(access.FarmId, cancellationToken)
            : null;
}

/// <summary>The farm as it was before, and when it will be deleted, once scheduled.</summary>
public sealed record FarmDeletionOutcome(FarmDeletionResult Result, Farm? Farm = null, DateTimeOffset? DueAt = null);

public enum FarmDeletionResult
{
    Changed,

    /// <summary>The farm was to be deleted, or kept, already.</summary>
    Unchanged,

    /// <summary>Only owners can do this, and the user is not one, or not any more.</summary>
    OwnerRequired,
}
