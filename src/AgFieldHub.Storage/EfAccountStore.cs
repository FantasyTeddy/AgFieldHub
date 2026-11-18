using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage.Passwords;
using Microsoft.AspNetCore.Identity;

namespace AgFieldHub.Storage;

/// <summary>Accounts through ASP.NET Core Identity, which hashes passwords and locks out repeated failures (ADR-0018).</summary>
public sealed class EfAccountStore(UserManager<AgFieldHubUser> users) : IAccountStore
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
        return new PasswordCheck(PasswordCheckResult.Success, user.ToAccount());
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
            return new AccountChange(failure);
        }

        // The email address is also the user name, the login (ACC-04). Both are validated and saved together.
        user.UserName = newEmail;
        user.Email = newEmail;
        await users.UpdateNormalizedUserNameAsync(user);
        await users.UpdateNormalizedEmailAsync(user);
        var result = await users.UpdateAsync(user);
        if (result.Succeeded)
        {
            return new AccountChange(AccountChangeResult.Changed, user.ToAccount());
        }

        var codes = result.Errors.Select(error => error.Code).ToHashSet(StringComparer.Ordinal);
        return new AccountChange(
            codes.Contains(nameof(IdentityErrorDescriber.DuplicateEmail)) || codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName))
                ? AccountChangeResult.EmailTaken
                : AccountChangeResult.InvalidEmail);
    }

    public async Task<AccountChange> ChangePasswordAsync(
        Guid id, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var (user, failure) = await CheckCurrentPasswordAsync(id, currentPassword);
        if (user is null)
        {
            return new AccountChange(failure);
        }

        var result = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (result.Succeeded)
        {
            return new AccountChange(AccountChangeResult.Changed, user.ToAccount());
        }

        var codes = result.Errors.Select(error => error.Code).ToHashSet(StringComparer.Ordinal);
        return new AccountChange(codes.Contains(CommonPasswordValidator.ErrorCode)
            ? AccountChangeResult.PasswordTooCommon
            : AccountChangeResult.PasswordTooShort);
    }

    /// <summary>
    /// Checks the current password as a login does: a locked account is refused, and a wrong password counts towards the
    /// lockout. Returns the user, or the reason for the refusal.
    /// </summary>
    private async Task<(AgFieldHubUser? User, AccountChangeResult Failure)> CheckCurrentPasswordAsync(Guid id, string password)
    {
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return (null, AccountChangeResult.NotFound);
        }

        if (await users.IsLockedOutAsync(user))
        {
            SpendHashingTime(password);
            return (null, AccountChangeResult.WrongPassword);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return (null, AccountChangeResult.WrongPassword);
        }

        await users.ResetAccessFailedCountAsync(user);
        return (user, AccountChangeResult.Changed);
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
