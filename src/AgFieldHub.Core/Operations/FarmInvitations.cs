using System.ComponentModel.DataAnnotations;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Inviting people to a farm, and joining it (FRM-03). Inviting never tells whether an address has an account: every answer is the
/// same. An owner who has the link can find out by using it (architecture 5.4).
/// </summary>
public sealed class FarmInvitations(
    IFarmInvitationStore store, IInvitationStore adminInvitations, IFarmStore farms, IAccountStore accounts, ISettingsStore settings,
    WriteLock writeLock, TimeProvider time)
{
    /// <summary>The longest address of an account.</summary>
    private const int MaxEmailLength = 256;

    /// <summary>The invitations of the farm, newest first. Expired ones stay until an owner cancels them or makes a new link.</summary>
    public Task<IReadOnlyList<FarmInvitation>> ListAsync(Guid farmId, CancellationToken cancellationToken) =>
        store.ListAsync(farmId, cancellationToken);

    /// <summary>Whether someone without an account can create one with an invitation to a farm (ACC-02).</summary>
    public async Task<bool> NewAccountsAllowedAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        return current.RegistrationOpen || current.OwnersInviteNewAccounts;
    }

    /// <summary>
    /// Invites the address to the farm. An earlier invitation of the farm for it is replaced, so that only the newest link works.
    /// A farm without a name gets <paramref name="farmName"/>, because the invitation names the farm.
    /// </summary>
    public async Task<FarmInvitationOutcome> InviteAsync(
        FarmAccess access, string email, FarmRole role, string? farmName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        email = email.Trim();
        if (email.Length > MaxEmailLength || !new EmailAddressAttribute().IsValid(email))
        {
            return new FarmInvitationOutcome(FarmInvitationResult.InvalidEmail);
        }

        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var members = await farms.ListMembersAsync(access.FarmId, cancellationToken);
        if (!IsOwner(members, access.UserId) || await store.FindFarmAsync(access.FarmId, cancellationToken) is not { } farm)
        {
            return new FarmInvitationOutcome(FarmInvitationResult.OwnerRequired);
        }

        // The owner sees the addresses of the members anyway.
        if (HasMember(members, email))
        {
            return new FarmInvitationOutcome(FarmInvitationResult.AlreadyMember);
        }

        var now = time.GetUtcNow();
        if (await store.CountOpenAsync(access.FarmId, email, now, cancellationToken) >= FarmInvitation.MaximumOpen)
        {
            return new FarmInvitationOutcome(FarmInvitationResult.TooMany);
        }

        if (farm.Name is null)
        {
            if (Farm.NormaliseName(farmName) is not { } name)
            {
                return new FarmInvitationOutcome(FarmInvitationResult.InvalidFarmName);
            }

            farm.Name = name;
        }

        if (await store.FindByEmailAsync(access.FarmId, email, cancellationToken) is { } earlier)
        {
            store.Remove(earlier);
        }

        var token = Invitation.NewToken();
        var invitation = new FarmInvitation
        {
            Id = Guid.CreateVersion7(now),
            FarmId = access.FarmId,
            Email = email,
            NormalizedEmail = Invitation.Normalize(email),
            Role = role,
            TokenHash = Invitation.Hash(token),
            CreatedAt = now,
            ExpiresAt = now + Invitation.Lifetime,
            CreatedBy = access.UserId,
        };
        store.Add(invitation);
        await store.SaveChangesAsync(cancellationToken);
        return new FarmInvitationOutcome(FarmInvitationResult.Invited, invitation, token, farm.Name);
    }

    /// <summary>Makes a new link for an invitation. The old link stops working, and the invitation is valid again from now.</summary>
    public async Task<FarmInvitationOutcome> RenewAsync(FarmAccess access, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var members = await farms.ListMembersAsync(access.FarmId, cancellationToken);
        if (!IsOwner(members, access.UserId)
            || await store.FindFarmAsync(access.FarmId, cancellationToken) is not { } farm)
        {
            return new FarmInvitationOutcome(FarmInvitationResult.OwnerRequired);
        }

        if (await store.FindAsync(access.FarmId, id, cancellationToken) is not { } invitation)
        {
            return new FarmInvitationOutcome(FarmInvitationResult.NotFound);
        }

        if (HasMember(members, invitation.Email))
        {
            return new FarmInvitationOutcome(FarmInvitationResult.AlreadyMember);
        }

        var now = time.GetUtcNow();
        if (await store.CountOpenAsync(access.FarmId, invitation.Email, now, cancellationToken) >= FarmInvitation.MaximumOpen)
        {
            return new FarmInvitationOutcome(FarmInvitationResult.TooMany);
        }

        var token = Invitation.NewToken();
        invitation.TokenHash = Invitation.Hash(token);
        invitation.ExpiresAt = now + Invitation.Lifetime;
        // The page and the email name who invites; the owner who made it first may have left.
        invitation.CreatedBy = access.UserId;
        await store.SaveChangesAsync(cancellationToken);
        return new FarmInvitationOutcome(FarmInvitationResult.Invited, invitation, token, farm.Name);
    }

    public async Task<FarmInvitationResult> CancelAsync(FarmAccess access, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (!IsOwner(await farms.ListMembersAsync(access.FarmId, cancellationToken), access.UserId))
        {
            return FarmInvitationResult.OwnerRequired;
        }

        if (await store.FindAsync(access.FarmId, id, cancellationToken) is not { } invitation)
        {
            return FarmInvitationResult.NotFound;
        }

        store.Remove(invitation);
        await store.SaveChangesAsync(cancellationToken);
        return FarmInvitationResult.Cancelled;
    }

    /// <summary>What the page behind a link shows, if the link still works. <paramref name="userId"/> is who is logged in, if anyone.</summary>
    public async Task<InvitationToFarm?> FindValidAsync(string token, Guid? userId, CancellationToken cancellationToken)
    {
        if (await FindAsync(token, cancellationToken) is not { } invitation
            || await store.FindFarmAsync(invitation.FarmId, cancellationToken) is not { } farm)
        {
            return null;
        }

        var inviter = await accounts.FindAsync(invitation.CreatedBy, cancellationToken);
        var isMember = userId is { } user && await farms.FindAccessAsync(farm.Id, user, cancellationToken) is not null;
        return new InvitationToFarm(invitation, farm.Name, inviter?.Name, await NewAccountsAllowedAsync(cancellationToken), isMember);
    }

    /// <summary>The user joins the farm with their account. The invitation ends with it.</summary>
    public async Task<FarmJoining> JoinAsync(string token, Guid userId, CancellationToken cancellationToken)
    {
        // Under the write lock, so that a link sent twice at the same time lets one person in.
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await FindAsync(token, cancellationToken) is not { } invitation
            || await store.FindFarmAsync(invitation.FarmId, cancellationToken) is not { } farm)
        {
            return new FarmJoining(FarmJoiningResult.InvalidLink);
        }

        // An owner who tries out the link does not use it up.
        if (await farms.FindAccessAsync(farm.Id, userId, cancellationToken) is not null)
        {
            return new FarmJoining(FarmJoiningResult.AlreadyMember);
        }

        store.AddMember(new FarmMember { FarmId = farm.Id, UserId = userId, Role = invitation.Role, JoinedAt = time.GetUtcNow() });
        store.Remove(invitation);
        await store.SaveChangesAsync(cancellationToken);
        return new FarmJoining(FarmJoiningResult.Joined, farm, invitation.Role);
    }

    /// <summary>
    /// Creates an account with the invited address, which is a member of the farm and has no farm of its own. The invitation ends
    /// with it. Null if the link does not work (any more).
    /// </summary>
    public async Task<FarmAcceptance?> AcceptAsync(string token, string password, string name, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await FindAsync(token, cancellationToken) is not { } invitation)
        {
            return null;
        }

        if (!await NewAccountsAllowedAsync(cancellationToken))
        {
            return new FarmAcceptance(null);
        }

        var creation = await accounts.CreateAsync(
            invitation.Email, password, name, isAdmin: false, cancellationToken, joins: invitation);
        if (creation.Result == AccountCreationResult.Created)
        {
            // An open invitation of an admin for the address has served its purpose.
            if (await adminInvitations.FindByEmailAsync(invitation.Email, cancellationToken) is { } other)
            {
                adminInvitations.Remove(other);
                await adminInvitations.SaveChangesAsync(cancellationToken);
            }
        }

        return new FarmAcceptance(creation);
    }

    private async Task<FarmInvitation?> FindAsync(string token, CancellationToken cancellationToken) =>
        await store.FindByTokenHashAsync(Invitation.Hash(token), cancellationToken) is { } invitation
        && invitation.ExpiresAt > time.GetUtcNow()
            ? invitation
            : null;

    private static bool HasMember(IReadOnlyList<FarmPerson> members, string email) =>
        members.Any(member => Invitation.Normalize(member.Email) == Invitation.Normalize(email));

    /// <summary>
    /// Checked again under the write lock: someone who has just lost the role can no longer use it.
    /// </summary>
    private static bool IsOwner(IReadOnlyList<FarmPerson> members, Guid userId) =>
        members.Any(member => member.UserId == userId && member.Role == FarmRole.Owner);
}

/// <summary>The result of inviting or renewing; the invitation, token and name of the farm are set when a new link was made.</summary>
public sealed record FarmInvitationOutcome(
    FarmInvitationResult Result, FarmInvitation? Invitation = null, string? Token = null, string? FarmName = null);

public enum FarmInvitationResult
{
    Invited,
    Cancelled,
    InvalidEmail,

    /// <summary>The farm has no name yet, and none that is accepted was given.</summary>
    InvalidFarmName,

    /// <summary>A member of the farm has this address.</summary>
    AlreadyMember,

    /// <summary><see cref="FarmInvitation.MaximumOpen"/> invitations are open.</summary>
    TooMany,

    /// <summary>Only owners can do this, and the user is not one, or not any more.</summary>
    OwnerRequired,

    /// <summary>The invitation was used or cancelled.</summary>
    NotFound,
}

/// <summary>An invitation as the invited person sees it. <c>InviterName</c> is null if that account has no name.</summary>
public sealed record InvitationToFarm(
    FarmInvitation Invitation, string? FarmName, string? InviterName, bool NewAccountsAllowed, bool AlreadyMember);

public enum FarmJoiningResult
{
    Joined,
    InvalidLink,
    AlreadyMember,
}

public sealed record FarmJoining(FarmJoiningResult Result, Farm? Farm = null, FarmRole Role = FarmRole.Member);

/// <summary>The result of creating an account with the invitation; <c>Creation</c> is null if that is not allowed.</summary>
public sealed record FarmAcceptance(AccountCreation? Creation);
