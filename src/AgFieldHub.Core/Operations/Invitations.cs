using System.ComponentModel.DataAnnotations;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Invitations (ACC-02, ACC-05): an admin invites one email address; the invited person enters a name and a password and gets an
/// account with that address. Each link works once and for <see cref="Invitation.Lifetime"/>.
/// </summary>
public sealed class Invitations(IInvitationStore store, IAccountStore accounts, WriteLock writeLock, TimeProvider time)
{
    public Task<IReadOnlyList<Invitation>> ListAsync(string? search, CancellationToken cancellationToken) =>
        store.ListAsync(search, cancellationToken);

    /// <summary>
    /// Invites the address. An earlier invitation of the same address is replaced, so that only the newest link works.
    /// </summary>
    public async Task<InvitationOutcome> InviteAsync(string email, Guid adminId, CancellationToken cancellationToken)
    {
        email = email.Trim();
        if (!new EmailAddressAttribute().IsValid(email))
        {
            return new InvitationOutcome(InvitationResult.InvalidEmail);
        }

        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await accounts.EmailExistsAsync(email, cancellationToken))
        {
            return new InvitationOutcome(InvitationResult.EmailTaken);
        }

        if (await store.FindByEmailAsync(email, cancellationToken) is { } earlier)
        {
            store.Remove(earlier);
        }

        var token = Invitation.NewToken();
        var now = time.GetUtcNow();
        var invitation = new Invitation
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            NormalizedEmail = Invitation.Normalize(email),
            TokenHash = Invitation.Hash(token),
            CreatedAt = now,
            ExpiresAt = now + Invitation.Lifetime,
            CreatedBy = adminId,
        };
        store.Add(invitation);
        await store.SaveChangesAsync(cancellationToken);
        return new InvitationOutcome(InvitationResult.Invited, invitation, token);
    }

    /// <summary>Makes a new link for an invitation. The old link stops working, and the invitation is valid again from now.</summary>
    public async Task<InvitationOutcome> RenewAsync(Guid id, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await store.FindAsync(id, cancellationToken) is not { } invitation)
        {
            return new InvitationOutcome(InvitationResult.NotFound);
        }

        var token = Invitation.NewToken();
        invitation.TokenHash = Invitation.Hash(token);
        invitation.ExpiresAt = time.GetUtcNow() + Invitation.Lifetime;
        await store.SaveChangesAsync(cancellationToken);
        return new InvitationOutcome(InvitationResult.Invited, invitation, token);
    }

    public async Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await store.FindAsync(id, cancellationToken) is not { } invitation)
        {
            return false;
        }

        store.Remove(invitation);
        await store.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>The invitation of a link, if the link still works.</summary>
    public async Task<Invitation?> FindValidAsync(string token, CancellationToken cancellationToken) =>
        await store.FindByTokenHashAsync(Invitation.Hash(token), cancellationToken) is { } invitation
        && invitation.ExpiresAt > time.GetUtcNow()
            ? invitation
            : null;

    /// <summary>Creates the account of an invitation with the chosen password and name. The invitation ends with it.</summary>
    public async Task<InvitationAcceptance> AcceptAsync(string token, string password, string name, CancellationToken cancellationToken)
    {
        // Under the write lock, so that a link sent twice at the same time creates one account.
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (await FindValidAsync(token, cancellationToken) is not { } invitation)
        {
            return new InvitationAcceptance(null);
        }

        var creation = await accounts.CreateAsync(invitation.Email, password, name, isAdmin: false, cancellationToken);
        if (creation.Result == AccountCreationResult.Created)
        {
            store.Remove(invitation);
            await store.SaveChangesAsync(cancellationToken);
        }

        return new InvitationAcceptance(creation);
    }
}

/// <summary>The result of inviting or renewing; the token is set when a new link was made.</summary>
public sealed record InvitationOutcome(InvitationResult Result, Invitation? Invitation = null, string? Token = null);

public enum InvitationResult
{
    Invited,
    InvalidEmail,

    /// <summary>An account with this address exists already.</summary>
    EmailTaken,

    NotFound,
}

/// <summary>The result of accepting an invitation; <c>Creation</c> is null if the link does not work (any more).</summary>
public sealed record InvitationAcceptance(AccountCreation? Creation);
