using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Deleting an account (ACC-09): by its user, after confirming the password, or by an admin. The account is locked at once
/// and deleted for good after <see cref="Period"/>; until then, its user cancels the deletion at login, or an admin cancels
/// it. The server always keeps at least one active admin, and each farm with other members an owner (FRM-05).
/// </summary>
public sealed class AccountDeletion(
    IAccountStore accounts, IFarmStore farms, ISessionStore sessions, WriteLock writeLock, TimeProvider time)
{
    /// <summary>How long an account or a farm stays locked before it is deleted for good.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromDays(7);

    /// <summary>What happens to each farm of the user when they delete their account, in the order in which they joined.</summary>
    public async Task<IReadOnlyList<FarmAtDeletion>> PreviewAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = new List<FarmAtDeletion>();
        foreach (var (farm, role) in await farms.ListAsync(id, cancellationToken))
        {
            var others = (await farms.ListMembersAsync(farm.Id, cancellationToken)).Where(member => member.UserId != id).ToList();
            var outcome = farm.DeletionDueAt is not null ? FarmOutcome.DeletionScheduled
                : others.Count == 0 ? FarmOutcome.Deleted
                : role == FarmRole.Owner && !others.Any(member => member.IsActiveOwner) ? FarmOutcome.NeedsChoice
                : FarmOutcome.Stays;
            result.Add(new FarmAtDeletion(
                farm, outcome,
                outcome == FarmOutcome.NeedsChoice ? [.. others.Where(member => member.Account == AccountState.Active)] : []));
        }

        return result;
    }

    /// <summary>
    /// The user deletes their own account: locks it and schedules its deletion. For each farm that would be without an owner, they
    /// choose a new one or delete it too. Those without other members must be named as deleted too. The choices are refused if they do
    /// not fit the farms as they are now, so that no farm is deleted of which the user has not seen that.
    /// </summary>
    public async Task<AccountDeletionOutcome> ScheduleOwnAsync(
        Guid id, IReadOnlyList<FarmChoice> choices, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var named = (await PreviewAsync(id, cancellationToken))
            .Where(farm => farm.Outcome is FarmOutcome.NeedsChoice or FarmOutcome.Deleted).ToList();
        // A farm without other members has no candidates, so it can only be named as deleted.
        var fits = choices.Count == named.Count
            && named.All(farm => choices.Any(choice => choice.FarmId == farm.Farm.Id
                && (choice.NewOwner is not { } person || farm.Candidates.Any(candidate => candidate.UserId == person))));
        // A farm without other members goes with the account anyway.
        var chosen = named.Where(farm => farm.Outcome == FarmOutcome.NeedsChoice).Select(farm => farm.Farm.Id).ToHashSet();
        return fits
            ? await ScheduleAsync(id, [.. choices.Where(choice => chosen.Contains(choice.FarmId))], cancellationToken)
            : new AccountDeletionOutcome(AccountDeletionResult.FarmsNeedChoice);
    }

    /// <summary>
    /// An admin deletes the account. A farm that is then without an owner gets one when the account is deleted for good, unless it
    /// has one by then.
    /// </summary>
    public async Task<AccountDeletionOutcome> ScheduleByAdminAsync(Guid id, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        return await ScheduleAsync(id, [], cancellationToken);
    }

    private async Task<AccountDeletionOutcome> ScheduleAsync(Guid id, IReadOnlyList<FarmChoice> choices, CancellationToken cancellationToken)
    {
        var dueAt = time.GetUtcNow() + Period;
        switch (await accounts.SetDeletionAsync(id, dueAt, cancellationToken, choices))
        {
            case RoleChangeResult.NotFound:
                return new AccountDeletionOutcome(AccountDeletionResult.NotFound);
            case RoleChangeResult.LastAdmin:
                return new AccountDeletionOutcome(AccountDeletionResult.LastAdmin);
            case RoleChangeResult.Unchanged:
                return new AccountDeletionOutcome(AccountDeletionResult.Unchanged);
        }

        await sessions.RemoveAllOfUserAsync(id, except: null, CancellationToken.None);
        return new AccountDeletionOutcome(AccountDeletionResult.Scheduled, dueAt);
    }

    /// <summary>
    /// The farms that are deleted together with the account and kept if its deletion is cancelled: those without other members, and
    /// those the user chose.
    /// </summary>
    public async Task<IReadOnlyList<Farm>> ListFarmsDeletedWithAsync(Guid id, CancellationToken cancellationToken)
    {
        var chosen = (await farms.ListAsync(id, cancellationToken)).Select(row => row.Farm)
            .Where(farm => farm.DeletedWithAccount && farm.DeletedBy == id).Select(farm => farm.Id).ToHashSet();
        return [.. (await PreviewAsync(id, cancellationToken))
            .Where(farm => farm.Outcome == FarmOutcome.Deleted || chosen.Contains(farm.Farm.Id))
            .Select(farm => farm.Farm)];
    }

    /// <summary>Cancels the deletion: the account and all its data are as before. A new owner of a farm keeps the role.</summary>
    public async Task<RoleChangeResult> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        return await accounts.SetDeletionAsync(id, dueAt: null, cancellationToken);
    }

    /// <summary>Deletes the accounts whose period has passed: part of the daily run.</summary>
    public Task<DeletionRun> DeleteDueAsync(CancellationToken cancellationToken) =>
        DeletionRun.RunAsync(accounts.ListDueForDeletionAsync, accounts.DeleteAccountAsync, writeLock, time, cancellationToken);
}

/// <summary>A farm of a user who deletes their account. The candidates are the members who can become its owner, if one is needed.</summary>
public sealed record FarmAtDeletion(Farm Farm, FarmOutcome Outcome, IReadOnlyList<FarmPerson> Candidates);

/// <summary>What happens to a farm when a member deletes their account (FRM-05).</summary>
public enum FarmOutcome
{
    /// <summary>It would be without an owner who can log in: the user chooses a new one, or deletes it too.</summary>
    NeedsChoice,

    /// <summary>It has no other members, so it is deleted with the account.</summary>
    Deleted,

    /// <summary>It stays with its other members.</summary>
    Stays,

    /// <summary>An owner deleted it already.</summary>
    DeletionScheduled,
}

/// <summary>Whether the deletion was scheduled, and for when.</summary>
public sealed record AccountDeletionOutcome(AccountDeletionResult Result, DateTimeOffset? DueAt = null);

public enum AccountDeletionResult
{
    Scheduled,
    NotFound,

    /// <summary>The server would be left without an active admin (ACC-03).</summary>
    LastAdmin,

    /// <summary>The account is to be deleted already.</summary>
    Unchanged,

    /// <summary>The choices do not fit the farms as they are now (FRM-05).</summary>
    FarmsNeedChoice,
}
