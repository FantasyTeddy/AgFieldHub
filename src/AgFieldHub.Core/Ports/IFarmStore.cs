using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores farms and their members (ADR-0038).</summary>
public interface IFarmStore
{
    /// <summary>The farms the user is a member of, with their role, in the order in which they joined.</summary>
    Task<IReadOnlyList<(Farm Farm, FarmRole Role)>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The user as a member of the farm. Null if they are not one, and also if there is no such farm.</summary>
    Task<FarmAccess?> FindAccessAsync(Guid farmId, Guid userId, CancellationToken cancellationToken);

    Task AddAsync(Farm farm, FarmMember owner, CancellationToken cancellationToken);

    /// <summary>Renames the farm; false if it does not exist any more.</summary>
    Task<bool> SetNameAsync(Guid farmId, string name, CancellationToken cancellationToken);
}
