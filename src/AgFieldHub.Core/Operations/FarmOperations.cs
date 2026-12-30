using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>What people do with farms themselves (FRM-01). Names are given as <see cref="Farm.NormaliseName"/> returns them.</summary>
public sealed class FarmOperations(IFarmStore store, WriteLock writeLock, FarmWriteLock farmWriteLock, TimeProvider time)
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
        using var _ = await farmWriteLock.AcquireAsync(cancellationToken);
        return await store.SetNameAsync(access.FarmId, name, cancellationToken);
    }

    /// <summary>The members of the farm, in the order in which they joined.</summary>
    public Task<IReadOnlyList<FarmPerson>> ListMembersAsync(Guid farmId, CancellationToken cancellationToken) =>
        store.ListMembersAsync(farmId, cancellationToken);

    /// <summary>An owner makes a member an owner or the other way round (FRM-02).</summary>
    public async Task<MembershipChange> SetRoleAsync(FarmAccess access, Guid userId, FarmRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var _ = await writeLock.AcquireAsync(cancellationToken);
        var members = await store.ListMembersAsync(access.FarmId, cancellationToken);
        var result = Check(members, access.UserId, userId, staysOwner: role == FarmRole.Owner);
        if (result == MembershipChange.Done)
        {
            await store.SetRoleAsync(access.FarmId, userId, role, cancellationToken);
        }

        return result;
    }

    /// <summary>An owner removes a member, or a member leaves (FRM-04).</summary>
    public async Task<MembershipChange> RemoveMemberAsync(FarmAccess access, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var _ = await writeLock.AcquireAsync(cancellationToken);
        var members = await store.ListMembersAsync(access.FarmId, cancellationToken);
        var result = Check(members, access.UserId, userId, staysOwner: false, leaving: access.UserId == userId);
        if (result == MembershipChange.Done)
        {
            await store.RemoveMemberAsync(access.FarmId, userId, cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Checks with the members as they are under the write lock: two owners who change each other at the same time must not
    /// leave the farm without an owner, and someone who has just lost the role can no longer use it.
    /// </summary>
    private static MembershipChange Check(
        IReadOnlyList<FarmPerson> members, Guid actor, Guid userId, bool staysOwner, bool leaving = false)
    {
        if (!leaving && members.FirstOrDefault(member => member.UserId == actor) is not { Role: FarmRole.Owner })
        {
            return MembershipChange.OwnerRequired;
        }

        if (members.FirstOrDefault(member => member.UserId == userId) is not { } person)
        {
            return MembershipChange.NotAMember;
        }

        // An owner whose account is locked does not count: nobody could manage the farm.
        return person.Role == FarmRole.Owner && !staysOwner && !members.Any(member => member.UserId != userId && member.IsActiveOwner)
            ? MembershipChange.LastOwner
            : MembershipChange.Done;
    }
}

/// <summary>The result of changing the role of a member or ending the membership.</summary>
public enum MembershipChange
{
    Done,

    /// <summary>The person is not a member of the farm, for example because another owner removed them before.</summary>
    NotAMember,

    /// <summary>Only owners can do this, and the user is not one, or not any more.</summary>
    OwnerRequired,

    /// <summary>The farm would be left without an owner who can log in (FRM-02).</summary>
    LastOwner,
}
