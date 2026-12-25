using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>The daily question whether there is a new release (OPS-06). AgFieldHub never updates itself.</summary>
public interface IUpdateCheck
{
    Task<UpdateStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Switches the check on, which asks soon, or off, which forgets what was found.</summary>
    Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken);
}

/// <summary>Where releases are published.</summary>
public interface IReleaseSource
{
    /// <summary>The tag of the newest full release, or null if none is published. Throws if there is no usable answer.</summary>
    Task<string?> GetLatestTagAsync(CancellationToken cancellationToken);
}
