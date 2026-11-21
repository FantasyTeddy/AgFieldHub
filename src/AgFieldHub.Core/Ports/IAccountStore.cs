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

    /// <summary>
    /// Disables the account from the given time, or enables it again with null (ACC-07). The last active admin cannot be
    /// disabled. The caller holds the <see cref="Operations.WriteLock"/>, so that two such changes cannot both pass the check.
    /// </summary>
    Task<RoleChangeResult> SetDisabledAsync(Guid id, DateTimeOffset? disabledAt, CancellationToken cancellationToken);

    /// <summary>
    /// Grants or takes away the admin role (ACC-03). The role of the last active admin cannot be taken away. The caller holds
    /// the <see cref="Operations.WriteLock"/>.
    /// </summary>
    Task<RoleChangeResult> SetAdminAsync(Guid id, bool isAdmin, CancellationToken cancellationToken);

    /// <summary>Whether any account is an admin. Until one is, AgFieldHub is not set up (ACC-01).</summary>
    Task<bool> AdminExistsAsync(CancellationToken cancellationToken);

    /// <summary>Creates an account. The password must meet the password rules (ADR-0018).</summary>
    Task<AccountCreation> CreateAsync(string email, string password, bool isAdmin, CancellationToken cancellationToken);
}

/// <summary>The result of creating an account. <c>Account</c> is set when it was created.</summary>
public sealed record AccountCreation(AccountCreationResult Result, Account? Account = null);

public enum AccountCreationResult
{
    Created,
    InvalidEmail,

    /// <summary>Another account has this email address.</summary>
    EmailTaken,

    PasswordTooShort,
    PasswordTooCommon,
}

/// <summary>The result of disabling or enabling an account, or of changing its role.</summary>
public enum RoleChangeResult
{
    Changed,

    /// <summary>The account is already in the requested state.</summary>
    Unchanged,

    /// <summary>The change would leave the server without an active admin.</summary>
    LastAdmin,

    NotFound,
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

    /// <summary>The password is right, but an admin disabled the account (ACC-07).</summary>
    Disabled,
}

/// <summary>The result of a password check. <see cref="Account"/> is set only on success.</summary>
public sealed record PasswordCheck(PasswordCheckResult Result, Account? Account = null);
