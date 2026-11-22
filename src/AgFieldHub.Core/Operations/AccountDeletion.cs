using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Deleting an account (ACC-09): by its user, after confirming the password, or by an admin. The account is locked at once
/// and deleted for good after <see cref="Period"/>; until then, its user cancels the deletion at login, or an admin cancels
/// it. The server always keeps at least one active admin.
/// </summary>
public sealed class AccountDeletion(IAccountStore accounts, ISessionStore sessions, WriteLock writeLock, TimeProvider time)
{
    /// <summary>How long the account stays locked before it is deleted for good.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromDays(7);

    /// <summary>Locks the account and schedules its deletion. Returns when it will be deleted, once scheduled.</summary>
    public async Task<(RoleChangeResult Result, DateTimeOffset? DueAt)> ScheduleAsync(Guid id, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var dueAt = time.GetUtcNow() + Period;
        var result = await accounts.SetDeletionAsync(id, dueAt, cancellationToken);
        if (result != RoleChangeResult.Changed)
        {
            return (result, null);
        }

        await sessions.RemoveAllOfUserAsync(id, except: null, CancellationToken.None);
        return (result, dueAt);
    }

    /// <summary>Cancels the deletion: the account and all its data are as before.</summary>
    public async Task<RoleChangeResult> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        return await accounts.SetDeletionAsync(id, dueAt: null, cancellationToken);
    }

    /// <summary>
    /// Deletes the accounts whose period has passed: part of the daily run. An account that cannot be deleted is reported
    /// and tried again with the next run; the others are deleted all the same.
    /// </summary>
    public async Task<AccountDeletionRun> DeleteDueAsync(CancellationToken cancellationToken)
    {
        var deleted = 0;
        var failed = new List<(Guid, Exception)>();
        foreach (var id in await accounts.ListDueForDeletionAsync(time.GetUtcNow(), cancellationToken))
        {
            // One account at a time under the write lock, checked again: a deletion may have been cancelled meanwhile.
            using var writing = await writeLock.AcquireAsync(cancellationToken);
            try
            {
                if ((await accounts.ListDueForDeletionAsync(time.GetUtcNow(), cancellationToken)).Contains(id))
                {
                    await accounts.DeleteAccountAsync(id, cancellationToken);
                    deleted++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed.Add((id, exception));
            }
        }

        return new AccountDeletionRun(deleted, failed);
    }
}

/// <summary>What a daily run deleted, and which accounts could not be deleted, with the reason.</summary>
public sealed record AccountDeletionRun(int Deleted, IReadOnlyList<(Guid Id, Exception Error)> Failed);
