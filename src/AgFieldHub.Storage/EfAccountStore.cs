using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage.Passwords;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

/// <summary>Accounts through ASP.NET Core Identity, which hashes passwords and locks out repeated failures (ADR-0018).</summary>
public sealed class EfAccountStore(UserManager<AgFieldHubUser> users, AgFieldHubDbContext db, NewAccounts newAccounts, TimeProvider time) : IAccountStore
{
    private static string? s_unusedHash;

    public async Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(id.ToString());
        return user?.ToAccount();
    }

    public async Task<PasswordCheck> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            SpendHashingTime(password);
            return new PasswordCheck(PasswordCheckResult.Failed);
        }

        if (await users.IsLockedOutAsync(user))
        {
            SpendHashingTime(password);
            return new PasswordCheck(PasswordCheckResult.LockedOut);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return new PasswordCheck(await users.IsLockedOutAsync(user) ? PasswordCheckResult.LockedOut : PasswordCheckResult.Failed);
        }

        await users.ResetAccessFailedCountAsync(user);

        // Only someone who knows the password learns that the account is disabled or not confirmed yet.
        // An unconfirmed account is said to be unconfirmed before anything else: cancelling its deletion at login must not
        // log in to an address nobody confirmed (review of M4 part 3).
        return user.DisabledAt is not null ? new PasswordCheck(PasswordCheckResult.Disabled)
            : user.ConfirmationPending ? new PasswordCheck(PasswordCheckResult.NotConfirmed)
            : user.DeletionDueAt is { } due ? new PasswordCheck(PasswordCheckResult.DeletionScheduled, user.ToAccount(), due)
            : new PasswordCheck(PasswordCheckResult.Success, user.ToAccount());
    }

    /// <summary>
    /// Checks the password against a hash of no account, so that unknown and locked accounts take as long to answer as a
    /// wrong password. Otherwise the time of the answer would tell whether an account exists.
    /// </summary>
    private void SpendHashingTime(string password)
    {
        var nobody = new AgFieldHubUser();
        s_unusedHash ??= users.PasswordHasher.HashPassword(nobody, "the password of no account");
        users.PasswordHasher.VerifyHashedPassword(nobody, s_unusedHash, password);
    }

    public async Task<AccountChange> ChangeEmailAsync(
        Guid id, string currentPassword, string newEmail, CancellationToken cancellationToken)
    {
        var (user, failure) = await CheckCurrentPasswordAsync(id, currentPassword);
        if (user is null)
        {
            return failure;
        }

        return await SetEmailAsync(user, newEmail);
    }

    public async Task<(AccountChange Change, string? Token)> CreateEmailChangeTokenAsync(
        Guid id, string currentPassword, string newEmail, CancellationToken cancellationToken)
    {
        var (user, failure) = await CheckCurrentPasswordAsync(id, currentPassword);
        if (user is null)
        {
            return (failure, null);
        }

        // The rules are checked on a copy, so that nothing of the account is changed.
        var changed = new AgFieldHubUser { Id = user.Id, UserName = newEmail, Email = newEmail };
        foreach (var validator in users.UserValidators)
        {
            var validation = await validator.ValidateAsync(users, changed);
            if (!validation.Succeeded)
            {
                return (new AccountChange(EmailProblem(validation)), null);
            }
        }

        var result = await users.UpdateSecurityStampAsync(user);
        return result.Succeeded
            ? (new AccountChange(AccountChangeResult.Changed, user.ToAccount()), await users.GenerateChangeEmailTokenAsync(user, newEmail))
            : throw Unexpected(result);
    }

    public async Task<AccountChange> ConfirmEmailChangeAsync(
        Guid id, string newEmail, string token, string password, CancellationToken cancellationToken)
    {
        // The link first, so that a wrong password tells nothing about a link that does not work.
        if (await users.FindByIdAsync(id.ToString()) is not { ConfirmationPending: false, DisabledAt: null, DeletionDueAt: null } user
            || !await users.VerifyUserTokenAsync(
                user, users.Options.Tokens.ChangeEmailTokenProvider, UserManager<AgFieldHubUser>.GetChangeEmailTokenPurpose(newEmail), token))
        {
            return new AccountChange(AccountChangeResult.InvalidLink);
        }

        var (confirmed, failure) = await CheckCurrentPasswordAsync(id, password);
        return confirmed is null ? failure : await SetEmailAsync(confirmed, newEmail);
    }

    private async Task<AccountChange> SetEmailAsync(AgFieldHubUser user, string newEmail)
    {
        // The email address is also the user name, the login (ACC-04). Both are validated and saved together, with a new
        // security stamp: links sent to the old address, for example to set a new password, stop working.
        var previous = user.Email;
        user.UserName = newEmail;
        user.Email = newEmail;
        await users.UpdateNormalizedUserNameAsync(user);
        await users.UpdateNormalizedEmailAsync(user);
        var result = await users.UpdateSecurityStampAsync(user);
        return result.Succeeded
            ? new AccountChange(AccountChangeResult.Changed, user.ToAccount(), PreviousEmail: previous)
            : new AccountChange(EmailProblem(result));
    }

    private static AccountChangeResult EmailProblem(IdentityResult result)
    {
        var codes = Codes(result);
        return codes.Contains(nameof(IdentityErrorDescriber.DuplicateEmail)) || codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName))
                ? AccountChangeResult.EmailTaken
            : codes.Contains(nameof(IdentityErrorDescriber.InvalidEmail)) || codes.Contains(nameof(IdentityErrorDescriber.InvalidUserName))
                ? AccountChangeResult.InvalidEmail
            : throw Unexpected(result);
    }

    public async Task<AccountChange> ChangePasswordAsync(
        Guid id, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var (user, failure) = await CheckCurrentPasswordAsync(id, currentPassword);
        if (user is null)
        {
            return failure;
        }

        // The current password was checked above. UserManager.ChangePasswordAsync would check it again, which costs a
        // second slow hash (NFR-03), so the new password is validated and hashed here.
        foreach (var validator in users.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(users, user, newPassword);
            if (validation.Succeeded)
            {
                continue;
            }

            var codes = Codes(validation);
            if (codes.Contains(CommonPasswordValidator.ErrorCode))
            {
                return new AccountChange(AccountChangeResult.PasswordTooCommon);
            }

            if (codes.Contains(nameof(IdentityErrorDescriber.PasswordTooShort)))
            {
                return new AccountChange(AccountChangeResult.PasswordTooShort);
            }

            throw Unexpected(validation);
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, newPassword);
        var result = await users.UpdateSecurityStampAsync(user);
        return result.Succeeded ? new AccountChange(AccountChangeResult.Changed, user.ToAccount()) : throw Unexpected(result);
    }

    public async Task<RoleChangeResult> SetDisabledAsync(Guid id, DateTimeOffset? disabledAt, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(id.ToString()) is not { } user)
        {
            return RoleChangeResult.NotFound;
        }

        if ((user.DisabledAt is null) == (disabledAt is null))
        {
            return RoleChangeResult.Unchanged;
        }

        if (disabledAt is not null && user.IsAdmin && !await OtherActiveAdminExistsAsync(id, cancellationToken))
        {
            return RoleChangeResult.LastAdmin;
        }

        user.DisabledAt = disabledAt;
        var result = await users.UpdateAsync(user);
        return result.Succeeded ? RoleChangeResult.Changed : throw Unexpected(result);
    }

    public async Task<RoleChangeResult> SetAdminAsync(Guid id, bool isAdmin, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(id.ToString()) is not { } user)
        {
            return RoleChangeResult.NotFound;
        }

        if (user.IsAdmin == isAdmin)
        {
            return RoleChangeResult.Unchanged;
        }

        if (!isAdmin && user.DisabledAt is null && user.DeletionDueAt is null && !await OtherActiveAdminExistsAsync(id, cancellationToken))
        {
            return RoleChangeResult.LastAdmin;
        }

        user.IsAdmin = isAdmin;
        var result = await users.UpdateAsync(user);
        return result.Succeeded ? RoleChangeResult.Changed : throw Unexpected(result);
    }

    public async Task<Account?> SetNameAsync(Guid id, string name, CancellationToken cancellationToken)
    {
        var named = new AgFieldHubUser();
        named.SetName(name);

        // In one statement, so that it does not fail when the account changes at the same moment, for example with a login. The
        // new stamp keeps such a change from writing the old name back.
        var stamp = Guid.NewGuid().ToString();
        await db.Users.Where(user => user.Id == id).ExecuteUpdateAsync(
            user => user.SetProperty(u => u.Name, named.Name)
                .SetProperty(u => u.NormalizedName, named.NormalizedName)
                .SetProperty(u => u.ConcurrencyStamp, stamp),
            cancellationToken);
        return (await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == id, cancellationToken))?.ToAccount();
    }

    public Task<bool> HasNameAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(user => user.Id == id && user.Name != null, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(user => ids.Contains(user.Id))
                .ToDictionaryAsync(user => user.Id, user => user.Name ?? user.Email ?? string.Empty, cancellationToken);

    // The ids are version 7 GUIDs, stored as text: their order is that of creation.
    public Task<string?> GetFirstAdminLanguageAsync(CancellationToken cancellationToken) =>
        db.Users.Where(user => user.IsAdmin).OrderBy(user => user.Id).Select(user => user.Language).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> AdminExistsAsync(CancellationToken cancellationToken) =>
        users.Users.AnyAsync(user => user.IsAdmin, cancellationToken);

    public async Task<AccountCreation> CreateAsync(
        string email, string password, string? name, bool isAdmin, CancellationToken cancellationToken, bool confirmationPending = false,
        FarmInvitation? joins = null)
    {
        var user = new AgFieldHubUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            IsAdmin = isAdmin,
            ConfirmationPending = confirmationPending,
        };
        if (name is not null)
        {
            user.SetName(name);
        }

        var result = await newAccounts.CreateAsync(user, password, joins);
        if (result.Succeeded)
        {
            return new AccountCreation(AccountCreationResult.Created, user.ToAccount());
        }

        var codes = Codes(result);
        return new AccountCreation(
            codes.Contains(nameof(IdentityErrorDescriber.DuplicateEmail)) || codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName))
                ? AccountCreationResult.EmailTaken
                : codes.Contains(nameof(IdentityErrorDescriber.InvalidEmail)) || codes.Contains(nameof(IdentityErrorDescriber.InvalidUserName))
                    ? AccountCreationResult.InvalidEmail
                    : codes.Contains(CommonPasswordValidator.ErrorCode)
                        ? AccountCreationResult.PasswordTooCommon
                        : codes.Contains(nameof(IdentityErrorDescriber.PasswordTooShort))
                            ? AccountCreationResult.PasswordTooShort
                            : throw Unexpected(result));
    }

    public async Task<(Account Account, bool Disabled)?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        await users.FindByEmailAsync(email.Trim()) is { } user ? (user.ToAccount(), user.DisabledAt is not null || user.DeletionDueAt is not null) : null;

    public async Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken) =>
        await users.FindByEmailAsync(email) is not null;

    public async Task<(IReadOnlyList<AccountSummary> Accounts, int Total)> ListAsync(
        string? search, int skip, int take, CancellationToken cancellationToken)
    {
        var matching = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = search.Trim().ToUpperInvariant();
            matching = matching.Where(user => user.NormalizedEmail!.Contains(normalized) || user.NormalizedName!.Contains(normalized));
        }

        var total = await matching.CountAsync(cancellationToken);
        var accounts = await Summaries(matching.OrderByDescending(user => user.Id).Skip(skip).Take(take)).ToListAsync(cancellationToken);
        return (accounts, total);
    }

    public Task<AccountSummary?> FindSummaryAsync(Guid id, CancellationToken cancellationToken) =>
        Summaries(db.Users.AsNoTracking().Where(user => user.Id == id)).SingleOrDefaultAsync(cancellationToken);

    private IQueryable<AccountSummary> Summaries(IQueryable<AgFieldHubUser> accounts) =>
        accounts.Select(user => new AccountSummary(
            user.Id,
            user.Email ?? string.Empty,
            user.Name,
            user.IsAdmin,
            user.DisabledAt,
            // Of the farms the account owns.
            db.FarmMembers.Where(member => member.UserId == user.Id && member.Role == FarmRole.Owner)
                .Join(db.Devices, member => member.FarmId, device => device.FarmId, (member, device) => device)
                .Count(device => device.RevokedAt == null),
            db.FarmMembers.Where(member => member.UserId == user.Id && member.Role == FarmRole.Owner)
                .Join(db.Fields, member => member.FarmId, field => field.FarmId, (member, field) => field)
                .Count(field => field.TrashedAt == null),
            user.ConfirmationPending,
            user.DeletionDueAt));

    public async Task<string?> CreatePasswordResetTokenAsync(Guid id, CancellationToken cancellationToken, bool replaceEarlier = false)
    {
        if (await users.FindByIdAsync(id.ToString()) is not { } user)
        {
            return null;
        }

        // A new security stamp ends the links made before; sessions do not depend on it.
        if (replaceEarlier && !(await users.UpdateSecurityStampAsync(user)).Succeeded)
        {
            throw new InvalidOperationException("The earlier reset links could not be ended.");
        }

        return await users.GeneratePasswordResetTokenAsync(user);
    }

    public async Task<PasswordReset> ResetPasswordAsync(Guid id, string token, string newPassword, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(id.ToString()) is not { } user
            || !await users.VerifyUserTokenAsync(user, users.Options.Tokens.PasswordResetTokenProvider, UserManager<AgFieldHubUser>.ResetPasswordTokenPurpose, token))
        {
            return new PasswordReset(PasswordResetResult.InvalidLink);
        }

        // An account to be deleted is locked like a disabled one; its user cancels the deletion at login (ACC-09).
        if (user.DisabledAt is not null || user.DeletionDueAt is not null)
        {
            return new PasswordReset(PasswordResetResult.Disabled);
        }

        var result = await users.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            var codes = Codes(result);
            return new PasswordReset(
                codes.Contains(CommonPasswordValidator.ErrorCode) ? PasswordResetResult.PasswordTooCommon
                : codes.Contains(nameof(IdentityErrorDescriber.PasswordTooShort)) ? PasswordResetResult.PasswordTooShort
                : codes.Contains(nameof(IdentityErrorDescriber.InvalidToken)) ? PasswordResetResult.InvalidLink
                : throw Unexpected(result));
        }

        // Someone who can set a new password need not wait for a lockout of wrong guesses to end. The link came by mail, so
        // the address is confirmed too.
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        if (user.ConfirmationPending)
        {
            // Anyone may have signed up with this address, under any name: the person is asked for theirs (FRM-07).
            user.ConfirmationPending = false;
            user.ClearName();
            await users.UpdateAsync(user);
        }

        return new PasswordReset(PasswordResetResult.Reset, user.ToAccount());
    }

    public async Task<string?> CreateConfirmationTokenAsync(Guid id, CancellationToken cancellationToken) =>
        await users.FindByIdAsync(id.ToString()) is { ConfirmationPending: true } user
            ? await users.GenerateEmailConfirmationTokenAsync(user)
            : null;

    public async Task<Confirmation> ConfirmAsync(Guid id, string token, string password, CancellationToken cancellationToken)
    {
        // The link first, so that a wrong password tells nothing about a link that does not work.
        if (await users.FindByIdAsync(id.ToString()) is not { ConfirmationPending: true, DisabledAt: null, DeletionDueAt: null } user
            || !await users.VerifyUserTokenAsync(user, users.Options.Tokens.EmailConfirmationTokenProvider, UserManager<AgFieldHubUser>.ConfirmEmailTokenPurpose, token))
        {
            return new Confirmation(ConfirmationResult.InvalidLink);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            return new Confirmation(ConfirmationResult.WrongPassword);
        }

        if (!(await users.ConfirmEmailAsync(user, token)).Succeeded)
        {
            return new Confirmation(ConfirmationResult.InvalidLink);
        }

        user.ConfirmationPending = false;
        var result = await users.UpdateAsync(user);
        return result.Succeeded ? new Confirmation(ConfirmationResult.Confirmed, user.ToAccount()) : throw Unexpected(result);
    }

    public async Task<AccountChange> VerifyPasswordAsync(Guid id, string password, CancellationToken cancellationToken)
    {
        // As for changing the email address or password: a locked account is refused, and a wrong password counts.
        var (user, failure) = await CheckCurrentPasswordAsync(id, password);
        return user is null ? failure : new AccountChange(AccountChangeResult.Changed, user.ToAccount());
    }

    public async Task<RoleChangeResult> SetDeletionAsync(
        Guid id, DateTimeOffset? dueAt, CancellationToken cancellationToken, IReadOnlyList<FarmChoice>? farms = null)
    {
        if (await users.FindByIdAsync(id.ToString()) is not { } user)
        {
            return RoleChangeResult.NotFound;
        }

        if ((user.DeletionDueAt is null) == (dueAt is null))
        {
            return RoleChangeResult.Unchanged;
        }

        if (dueAt is not null && user.IsAdmin && user.DisabledAt is null && !await OtherActiveAdminExistsAsync(id, cancellationToken))
        {
            return RoleChangeResult.LastAdmin;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        user.DeletionDueAt = dueAt;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            throw Unexpected(result);
        }

        if (dueAt is null)
        {
            await EfFarmStore.CancelDeletionAsync(db.Farms.Where(farm => farm.DeletedBy == id && farm.DeletedWithAccount), cancellationToken);
        }

        foreach (var (farmId, newOwner) in farms ?? [])
        {
            if (newOwner is { } person)
            {
                await db.FarmMembers.Where(member => member.FarmId == farmId && member.UserId == person)
                    .ExecuteUpdateAsync(set => set.SetProperty(member => member.Role, FarmRole.Owner), cancellationToken);
            }
            else
            {
                await db.Farms.Where(farm => farm.Id == farmId)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(farm => farm.DeletionDueAt, dueAt)
                            .SetProperty(farm => farm.DeletedBy, id)
                            .SetProperty(farm => farm.DeletedWithAccount, true),
                        cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return RoleChangeResult.Changed;
    }

    public async Task<IReadOnlyList<Guid>> ListDueForDeletionAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        // Compared in memory: SQLite cannot compare DateTimeOffset values. The few accounts with a deletion are loaded.
        [.. (await users.Users.Where(user => user.DeletionDueAt != null).Select(user => new { user.Id, user.DeletionDueAt }).ToListAsync(cancellationToken))
            .Where(user => user.DeletionDueAt <= now)
            .Select(user => user.Id)];

    public async Task DeleteAccountAsync(Guid id, CancellationToken cancellationToken)
    {
        // In the order of the references, in one transaction, as for a field deleted for good (architecture 3.6).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // The farms without another member are deleted with the account, as are those the user chose. In the others, what the
        // user did stays (FRM-05).
        var farms = await db.FarmMembers
            .Where(member => member.UserId == id
                && (!db.FarmMembers.Any(other => other.FarmId == member.FarmId && other.UserId != id)
                    || db.Farms.Any(farm => farm.Id == member.FarmId && farm.DeletedBy == id && farm.DeletedWithAccount)))
            .Select(member => member.FarmId)
            .ToListAsync(cancellationToken);
        var owned = await db.FarmMembers
            .Where(member => member.UserId == id && member.Role == FarmRole.Owner && !farms.Contains(member.FarmId))
            .Select(member => member.FarmId)
            .ToListAsync(cancellationToken);
        await EfFarmStore.DeleteAllAsync(db, farms, cancellationToken);
        await db.Sessions.Where(session => session.UserId == id).ExecuteDeleteAsync(cancellationToken);
        await db.FarmMembers.Where(member => member.UserId == id).ExecuteDeleteAsync(cancellationToken);
        await db.FarmInvitations.Where(invitation => invitation.CreatedBy == id).ExecuteDeleteAsync(cancellationToken);
        await db.Farms.Where(farm => farm.DeletedBy == id)
            .ExecuteUpdateAsync(set => set.SetProperty(farm => farm.DeletedBy, (Guid?)null), cancellationToken);
        foreach (var farmId in owned)
        {
            await AppointOwnerAsync(farmId, cancellationToken);
        }

        // Open invitations of an admin are still valid without naming who made them.
        await db.Invitations.Where(invitation => invitation.CreatedBy == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(invitation => invitation.CreatedBy, (Guid?)null), cancellationToken);
        await db.Users.Where(user => user.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// The person who joined first becomes an owner if the farm has none who can log in (FRM-05). Someone who can log in goes first:
    /// otherwise, still nobody could manage the farm.
    /// </summary>
    private async Task AppointOwnerAsync(Guid farmId, CancellationToken cancellationToken)
    {
        var members = await new EfFarmStore(db).ListMembersAsync(farmId, cancellationToken);
        if (members.Any(member => member.IsActiveOwner))
        {
            return;
        }

        var next = members.FirstOrDefault(member => member.Account == AccountState.Active)
            ?? (members.Any(member => member.Role == FarmRole.Owner) ? null : members[0]);
        if (next is not null)
        {
            await db.FarmMembers.Where(member => member.FarmId == farmId && member.UserId == next.UserId)
                .ExecuteUpdateAsync(set => set.SetProperty(member => member.Role, FarmRole.Owner), cancellationToken);
        }
    }

    private Task<bool> OtherActiveAdminExistsAsync(Guid id, CancellationToken cancellationToken) =>
        users.Users.AnyAsync(user => user.Id != id && user.IsAdmin && user.DisabledAt == null && user.DeletionDueAt == null, cancellationToken);

    private static HashSet<string> Codes(IdentityResult result) =>
        result.Errors.Select(error => error.Code).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// An error that the user cannot fix by changing the input, for example a concurrent change of the account. It is not
    /// shown as a wrong input; the request fails instead.
    /// </summary>
    private static InvalidOperationException Unexpected(IdentityResult result) =>
        new($"The account could not be changed: {string.Join(", ", Codes(result))}");

    /// <summary>
    /// Checks the current password as a login does: a locked account is refused, and a wrong password counts towards the
    /// lockout. Returns the user, or the reason for the refusal.
    /// </summary>
    private async Task<(AgFieldHubUser? User, AccountChange Failure)> CheckCurrentPasswordAsync(Guid id, string password)
    {
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return (null, new AccountChange(AccountChangeResult.NotFound));
        }

        if (await users.IsLockedOutAsync(user))
        {
            var wait = user.LockoutEnd - time.GetUtcNow();
            return (null, new AccountChange(
                AccountChangeResult.Locked, RetryAfter: wait > TimeSpan.FromSeconds(1) ? wait : TimeSpan.FromSeconds(1)));
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return (null, new AccountChange(AccountChangeResult.WrongPassword));
        }

        await users.ResetAccessFailedCountAsync(user);
        return (user, new AccountChange(AccountChangeResult.Changed));
    }

    public async Task<Account?> SetPreferencesAsync(Guid id, Preferences preferences, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return null;
        }

        user.Language = preferences.Language;
        user.UnitSystem = preferences.UnitSystem;
        user.ColorScheme = preferences.ColorScheme;
        var result = await users.UpdateAsync(user);
        return result.Succeeded
            ? user.ToAccount()
            : throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
