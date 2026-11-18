using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>User accounts and their passwords (ADR-0018).</summary>
public interface IAccountStore
{
    Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Checks an email address and password, and counts failures towards the account's lockout.</summary>
    Task<PasswordCheck> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Sets the display preferences of the web interface. Returns null if the account does not exist.</summary>
    Task<Account?> SetPreferencesAsync(Guid id, Preferences preferences, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the email address, which is also the login, after checking the current password (UI-09). A wrong password
    /// counts towards the account's lockout, as at login.
    /// </summary>
    Task<AccountChange> ChangeEmailAsync(Guid id, string currentPassword, string newEmail, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the password after checking the current one (UI-09). The new password must meet the password rules
    /// (ADR-0018). A wrong password counts towards the account's lockout, as at login.
    /// </summary>
    Task<AccountChange> ChangePasswordAsync(Guid id, string currentPassword, string newPassword, CancellationToken cancellationToken);
}

/// <summary>The result of changing the email address or the password. <c>Account</c> is set when it changed.</summary>
public sealed record AccountChange(AccountChangeResult Result, Account? Account = null);

public enum AccountChangeResult
{
    Changed,

    /// <summary>The current password is wrong, or the account is locked after too many wrong passwords.</summary>
    WrongPassword,

    InvalidEmail,

    /// <summary>Another account has this email address.</summary>
    EmailTaken,

    /// <summary>The new password has fewer than 12 characters.</summary>
    PasswordTooShort,

    /// <summary>The new password is on the list of commonly used passwords.</summary>
    PasswordTooCommon,

    NotFound,
}

/// <summary>The display preferences of a user (UI-09).</summary>
/// <remarks>A null language means that the user has not chosen one; the web interface then follows the browser.</remarks>
public sealed record Preferences(string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme);

public enum PasswordCheckResult
{
    Success,
    Failed,
    LockedOut,
}

/// <summary>The result of a password check. <see cref="Account"/> is set only on success.</summary>
public sealed record PasswordCheck(PasswordCheckResult Result, Account? Account = null);
