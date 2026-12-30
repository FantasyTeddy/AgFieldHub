using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The <see cref="WriteLock"/> for changes in a farm. For a request of a person, it checks their rights again once no other change
/// can happen: while the request waited, they may have been removed from the farm or lost the role (FRM-02, FRM-04), or the farm may
/// have been deleted (FRM-08). One per request.
/// </summary>
public sealed class FarmWriteLock(WriteLock writeLock, IFarmStore farms)
{
    /// <summary>The person who makes the request; null for a device or a command, which are checked elsewhere.</summary>
    public FarmAccess? Access { get; set; }

    /// <summary>Whether only owners may do this.</summary>
    public bool OwnersOnly { get; set; }

    /// <exception cref="FarmAccessLostException">The person may not do this any more.</exception>
    public async Task<IDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        var writing = await writeLock.AcquireAsync(cancellationToken);
        try
        {
            if (Access is { } access)
            {
                var now = await farms.FindAccessAsync(access.FarmId, access.UserId, cancellationToken);
                if (now is null || now.Locked || (OwnersOnly && now.Role != FarmRole.Owner))
                {
                    throw new FarmAccessLostException(now);
                }
            }

            return writing;
        }
        catch
        {
            writing.Dispose();
            throw;
        }
    }
}

/// <summary>Someone lost the right to change something in a farm while the request waited. <c>Now</c> is what is left; null if nothing.</summary>
public sealed class FarmAccessLostException(FarmAccess? now) : Exception("The user may not do this in the farm any more.")
{
    public FarmAccess? Now { get; } = now;
}
