using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>Signing up without an invitation, when the admin allows it (ACC-02).</summary>
public sealed class Registration(IAccountStore accounts, ISettingsStore settings, IInvitationStore invitations, WriteLock writeLock)
{
    public async Task<bool> IsOpenAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).RegistrationOpen;

    /// <summary>
    /// Creates an account, if sign-up is open; null when it is closed. With email set up, the account waits for its address
    /// to be confirmed: <see cref="SignUp.ConfirmationPending"/>.
    /// </summary>
    public async Task<SignUp?> SignUpAsync(string email, string password, string name, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        if (!current.RegistrationOpen)
        {
            return null;
        }

        var creation = await accounts.CreateAsync(
            email.Trim(), password, name, isAdmin: false, cancellationToken, confirmationPending: current.EmailConfigured);

        // An open invitation of the address has served its purpose.
        if (creation.Result == AccountCreationResult.Created
            && await invitations.FindByEmailAsync(email, cancellationToken) is { } invitation)
        {
            invitations.Remove(invitation);
            await invitations.SaveChangesAsync(cancellationToken);
        }

        return new SignUp(creation, ConfirmationPending: current.EmailConfigured);
    }

    /// <summary>Opens or closes sign-up (admin area).</summary>
    public async Task SetOpenAsync(bool open, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        current.RegistrationOpen = open;
        await settings.SaveAsync(current, cancellationToken);
    }

    /// <summary>Lets owners of farms bring in people without an account, or not (admin area).</summary>
    public async Task SetOwnersInviteAsync(bool allowed, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        current.OwnersInviteNewAccounts = allowed;
        await settings.SaveAsync(current, cancellationToken);
    }
}

/// <summary>A sign-up: the created account, or why not; and whether its address must be confirmed before it can log in.</summary>
public sealed record SignUp(AccountCreation Creation, bool ConfirmationPending);
