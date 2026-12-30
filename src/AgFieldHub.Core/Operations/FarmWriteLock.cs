using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The <see cref="WriteLock"/> for what a person changes in a farm. It checks their rights again once no other change can happen:
/// while the request waited, they may have been removed from the farm or lost the role (FRM-02, FRM-04), or the farm may have been
/// deleted (FRM-08). It is the same lock for all farms.
/// </summary>
public sealed class FarmWriteLock(WriteLock writeLock, IFarmStore farms)
{
    /// <param name="access">The person and the farm, as they were when the request arrived.</param>
    /// <param name="atLeast">The role the change needs.</param>
    /// <param name="evenLocked">Whether this is possible while the farm is to be deleted; only for deleting it and cancelling that.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="FarmAccessLostException">The person may not do this, or not any more.</exception>
    public async Task<IDisposable> AcquireAsync(
        FarmAccess access, FarmRole atLeast, CancellationToken cancellationToken, bool evenLocked = false)
    {
        ArgumentNullException.ThrowIfNull(access);
        var writing = await writeLock.AcquireAsync(cancellationToken);
        try
        {
            var now = await farms.FindAccessAsync(access.FarmId, access.UserId, cancellationToken);
            return now is null || (now.Locked && !evenLocked) || (atLeast == FarmRole.Owner && now.Role != FarmRole.Owner)
                ? throw new FarmAccessLostException(now, evenLocked)
                : writing;
        }
        catch
        {
            writing.Dispose();
            throw;
        }
    }
}

/// <summary>Someone may not change something in a farm, for example because they lost the right while the request waited.</summary>
public sealed class FarmAccessLostException(FarmAccess? now, bool evenLocked) : Exception("The user may not do this in the farm.")
{
    /// <summary>What the person is in the farm now; null if they are not a member, or there is no such farm.</summary>
    public FarmAccess? Now { get; } = now;

    /// <summary>Whether the reason is that the farm is to be deleted.</summary>
    public bool BecauseLocked { get; } = now is { Locked: true } && !evenLocked;
}
