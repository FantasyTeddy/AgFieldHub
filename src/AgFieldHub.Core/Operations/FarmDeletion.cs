using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Deleting a farm (FRM-08): an owner locks it at once, and it is deleted for good after <see cref="AccountDeletion.Period"/>. Until
/// then, any owner can cancel it.
/// </summary>
public sealed class FarmDeletion(IFarmStore store, WriteLock writeLock, FarmWriteLock farmWriteLock, TimeProvider time)
{
    /// <summary>Locks the farm and schedules its deletion. Does nothing if it is to be deleted already.</summary>
    public async Task<FarmDeletionOutcome> ScheduleAsync(FarmAccess access, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await farmWriteLock.AcquireAsync(access, FarmRole.Owner, cancellationToken, evenLocked: true);
        var farm = await FindAsync(access, cancellationToken);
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
        using var writing = await farmWriteLock.AcquireAsync(access, FarmRole.Owner, cancellationToken, evenLocked: true);
        var farm = await FindAsync(access, cancellationToken);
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

    /// <summary>The farm of the owner; the lock has checked that it exists.</summary>
    private async Task<Farm> FindAsync(FarmAccess access, CancellationToken cancellationToken) =>
        await store.FindAsync(access.FarmId, cancellationToken) ?? throw new InvalidOperationException("The farm does not exist.");
}

/// <summary>The farm as it was before, and when it will be deleted, once scheduled.</summary>
public sealed record FarmDeletionOutcome(FarmDeletionResult Result, Farm Farm, DateTimeOffset? DueAt = null);

public enum FarmDeletionResult
{
    Changed,

    /// <summary>The farm was to be deleted, or kept, already.</summary>
    Unchanged,
}
