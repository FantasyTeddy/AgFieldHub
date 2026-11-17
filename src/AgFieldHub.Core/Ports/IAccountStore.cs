using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>User accounts and their passwords (ADR-0018).</summary>
public interface IAccountStore
{
    Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Checks an email address and password, and counts failures towards the account's lockout.</summary>
    Task<PasswordCheck> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Sets the language and unit system of the web interface. Returns null if the account does not exist.</summary>
    Task<Account?> SetPreferencesAsync(Guid id, string language, UnitSystem unitSystem, CancellationToken cancellationToken);
}

public enum PasswordCheckResult
{
    Success,
    Failed,
    LockedOut,
}

/// <summary>The result of a password check. <see cref="Account"/> is set only on success.</summary>
public sealed record PasswordCheck(PasswordCheckResult Result, Account? Account = null);
