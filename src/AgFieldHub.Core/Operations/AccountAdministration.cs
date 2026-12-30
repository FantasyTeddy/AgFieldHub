using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// What an admin changes on accounts (ACC-03, ACC-07): disabling and enabling them, and the admin role. The server always
/// keeps at least one active admin.
/// </summary>
public sealed class AccountAdministration(IAccountStore accounts, ISessionStore sessions, WriteLock writeLock, TimeProvider time)
{
    /// <summary>
    /// Disables the account: its user can no longer log in, and its sessions end at once. The devices of its farms are refused only if
    /// no other member can log in (FRM-01). All data is kept.
    /// </summary>
    public async Task<RoleChangeResult> DisableAsync(Guid id, CancellationToken cancellationToken)
    {
        // The write lock keeps two admins from disabling each other at the same time and leaving no admin.
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var result = await accounts.SetDisabledAsync(id, time.GetUtcNow(), cancellationToken);
        if (result is RoleChangeResult.Changed or RoleChangeResult.Unchanged)
        {
            await sessions.RemoveAllOfUserAsync(id, except: null, CancellationToken.None);
        }

        return result;
    }

    /// <summary>Enables a disabled account again, with all its data and devices.</summary>
    public async Task<RoleChangeResult> EnableAsync(Guid id, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        return await accounts.SetDisabledAsync(id, disabledAt: null, cancellationToken);
    }

    /// <summary>Grants or takes away the admin role.</summary>
    public async Task<RoleChangeResult> SetAdminAsync(Guid id, bool isAdmin, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        return await accounts.SetAdminAsync(id, isAdmin, cancellationToken);
    }
}
