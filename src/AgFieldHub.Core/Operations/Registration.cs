using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>Signing up without an invitation, when the admin allows it (ACC-02).</summary>
public sealed class Registration(IAccountStore accounts, ISettingsStore settings, IInvitationStore invitations, WriteLock writeLock)
{
    public async Task<bool> IsOpenAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).RegistrationOpen;

    /// <summary>Creates an account, if sign-up is open. Null when it is closed.</summary>
    public async Task<AccountCreation?> SignUpAsync(string email, string password, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (!await IsOpenAsync(cancellationToken))
        {
            return null;
        }

        var creation = await accounts.CreateAsync(email.Trim(), password, isAdmin: false, cancellationToken);

        // An open invitation of the address has served its purpose.
        if (creation.Result == AccountCreationResult.Created
            && await invitations.FindByEmailAsync(email, cancellationToken) is { } invitation)
        {
            invitations.Remove(invitation);
            await invitations.SaveChangesAsync(cancellationToken);
        }

        return creation;
    }

    /// <summary>Opens or closes sign-up (admin area).</summary>
    public async Task SetOpenAsync(bool open, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        current.RegistrationOpen = open;
        await settings.SaveAsync(current, cancellationToken);
    }
}
