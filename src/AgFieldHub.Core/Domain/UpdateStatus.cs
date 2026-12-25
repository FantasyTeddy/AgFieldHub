namespace AgFieldHub.Core.Domain;

/// <summary>What the update check knows (OPS-06). Kept in memory only: a server asks again after its start.</summary>
/// <param name="Enabled">Whether AgFieldHub asks for new releases.</param>
/// <param name="CheckedAt">When the last answer arrived; null before the first one.</param>
/// <param name="LatestVersion">The newest release, without a leading "v"; null if none is published yet, or none is known.</param>
/// <param name="UpdateAvailable">Whether that release is newer than this AgFieldHub.</param>
/// <param name="Failed">Whether the last check got no usable answer.</param>
public sealed record UpdateStatus(
    bool Enabled, DateTimeOffset? CheckedAt, string? LatestVersion, bool UpdateAvailable, bool Failed);
