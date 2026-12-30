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

    /// <summary>The members of the farm, in the order in which they joined.</summary>
    Task<IReadOnlyList<FarmPerson>> ListMembersAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>Changes the role. The invitations of someone who is no longer an owner end (FRM-03).</summary>
    Task SetRoleAsync(Guid farmId, Guid userId, FarmRole role, CancellationToken cancellationToken);

    /// <summary>Ends the membership. The fields, devices and history of the farm do not change (FRM-04); the invitations the person made end.</summary>
    Task RemoveMemberAsync(Guid farmId, Guid userId, CancellationToken cancellationToken);
}

/// <summary>A member of a farm as the other members see them (FRM-07). An account from version 0.9 may have no name yet.</summary>
public sealed record FarmPerson(Guid UserId, string? Name, string Email, FarmRole Role);
