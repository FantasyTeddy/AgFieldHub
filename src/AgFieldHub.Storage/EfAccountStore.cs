using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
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
