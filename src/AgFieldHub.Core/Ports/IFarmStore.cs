using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores farms and their members (ADR-0038).</summary>
public interface IFarmStore
{
    /// <summary>The user's membership in the farm they joined first, or null if they are in no farm.</summary>
    Task<FarmAccess?> FindFirstAccessAsync(Guid userId, CancellationToken cancellationToken);
}
