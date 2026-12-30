using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>The choice for a farm that would be without an owner: who becomes one, or null to delete it with the account.</summary>
public sealed record FarmChoice(Guid FarmId, Guid? NewOwner);

/// <summary>User accounts and their passwords (ADR-0018).</summary>
public interface IAccountStore
{
    Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Checks an email address and password, and counts failures towards the account's lockout.</summary>
    Task<PasswordCheck> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Sets the display preferences of the web interface. Returns null if the account does not exist.</summary>
    Task<Account?> SetPreferencesAsync(Guid id, Preferences preferences, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the name of the person (FRM-07), which must be valid: see <see cref="Account.NormaliseName"/>. Returns null if
    /// the account does not exist.
    /// </summary>
    Task<Account?> SetNameAsync(Guid id, string name, CancellationToken cancellationToken);

    /// <summary>Whether the account has a name. Until it has one, the web interface only asks for it (FRM-07).</summary>
    Task<bool> HasNameAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// What to call these people in the history of a farm: their names, or the email address of an account without a name.
    /// Accounts that were deleted are missing.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the email address, which is also the login, after checking the current password (UI-09). A wrong password
    /// counts towards the account's lockout, as at login.
    /// </summary>
    Task<AccountChange> ChangeEmailAsync(Guid id, string currentPassword, string newEmail, CancellationToken cancellationToken);

    /// <summary>
    /// A token for the link that confirms a new email address, after the checks of <see cref="ChangeEmailAsync"/>; nothing
    /// changes yet. It ends the links made before, so that only the last address asked for can be confirmed.
    /// </summary>
    Task<(AccountChange Change, string? Token)> CreateEmailChangeTokenAsync(
        Guid id, string currentPassword, string newEmail, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the email address with a token of that link and the password: whoever receives a link sent to a mistyped
    /// address does not know it, and must not get the account.
    /// </summary>
    Task<AccountChange> ConfirmEmailChangeAsync(
        Guid id, string newEmail, string token, string password, CancellationToken cancellationToken);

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

    /// <summary>The language the first admin, the one with the oldest account, chose; null if none was chosen.</summary>
    Task<string?> GetFirstAdminLanguageAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Creates an account with a farm of its own (FRM-01). Without a name, the user is asked for it (FRM-07). The password must meet the password rules (ADR-0018). With
    /// <paramref name="confirmationPending"/>, it cannot log in until its address is confirmed. With <paramref name="joins"/>, it is
    /// a member of the farm of that invitation instead of getting one of its own, and the invitation ends with it (FRM-03).
    /// </summary>
    Task<AccountCreation> CreateAsync(
        string email, string password, string? name, bool isAdmin, CancellationToken cancellationToken, bool confirmationPending = false,
        FarmInvitation? joins = null);

    /// <summary>
    /// Checks the password of the account, without changing anything. A wrong one counts towards the lockout of the account, and a locked account is
    /// refused (NFR-10).
    /// </summary>
    Task<AccountChange> VerifyPasswordAsync(Guid id, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Schedules the deletion of the account for the given time, or cancels it with null (ACC-09). The last active admin
    /// cannot be scheduled. What happens to the farms is stored with it: a new owner has the role at once and keeps it when the
    /// deletion is cancelled; a farm to be deleted too is locked with the account, and cancelling keeps it (FRM-05).
    /// </summary>
    Task<RoleChangeResult> SetDeletionAsync(
        Guid id, DateTimeOffset? dueAt, CancellationToken cancellationToken, IReadOnlyList<FarmChoice>? farms = null);

    /// <summary>The accounts whose deletion is due at the given time.</summary>
    Task<IReadOnlyList<Guid>> ListDueForDeletionAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the account for good, with its sessions and the farms that have no other member (ACC-09, FRM-05). Their original files are
    /// removed by the file cleanup, once nothing refers to them.
    /// </summary>
    Task DeleteAccountAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A token for the link that confirms the address of a new account; null if there is no such account.</summary>
    Task<string?> CreateConfirmationTokenAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Confirms the address with a token of the confirmation link and the password chosen at sign-up: only whoever signed up
    /// knows it, so the owner of an address someone else signed up with cannot be logged in to that account.
    /// </summary>
    Task<Confirmation> ConfirmAsync(Guid id, string token, string password, CancellationToken cancellationToken);

    /// <summary>The account with this address, regardless of letter case, and whether it is disabled.</summary>
    Task<(Account Account, bool Disabled)?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>Whether an account has this address, regardless of letter case.</summary>
    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// A page of accounts for the admin area (ACC-07), newest first, with the number of all that match. The search finds
    /// names and addresses that contain it, regardless of letter case.
    /// </summary>
    Task<(IReadOnlyList<AccountSummary> Accounts, int Total)> ListAsync(
        string? search, int skip, int take, CancellationToken cancellationToken);

    /// <summary>One account as the list of the admin area has it (ACC-07); null if there is none with this id.</summary>
    Task<AccountSummary?> FindSummaryAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// A token for a password reset link (ACC-05). It is valid for <see cref="PasswordResetLifetime"/> and ends when the
    /// password changes, so it can be used once. Null if the account does not exist.
    /// </summary>
    Task<string?> CreatePasswordResetTokenAsync(Guid id, CancellationToken cancellationToken, bool replaceEarlier = false);

    /// <summary>Sets a new password with a token from <see cref="CreatePasswordResetTokenAsync"/>, and lifts a lockout.</summary>
    Task<PasswordReset> ResetPasswordAsync(Guid id, string token, string newPassword, CancellationToken cancellationToken);

    /// <summary>How long a password reset link is valid.</summary>
    static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromHours(24);
}

/// <summary>
/// An account as the admin area lists it: the number of fields and devices of the farms it owns, never the fields themselves (ACC-03).
/// </summary>
public sealed record AccountSummary(
    Guid Id, string Email, string? Name, bool IsAdmin, DateTimeOffset? DisabledAt, int Devices, int Fields, bool ConfirmationPending = false,
    DateTimeOffset? DeletionDueAt = null);

/// <summary>The result of a password reset; <c>Account</c> is set when the password was changed.</summary>
public sealed record PasswordReset(PasswordResetResult Result, Account? Account = null);

public enum PasswordResetResult
{
    Reset,

    /// <summary>The link is unknown, expired, or was used already: the password changed since it was made.</summary>
    InvalidLink,

    /// <summary>The account is disabled (ACC-07); its password is not changed.</summary>
    Disabled,

    PasswordTooShort,
    PasswordTooCommon,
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

/// <summary>
/// The result of changing the email address or the password. <c>Account</c> is set when it changed, <c>PreviousEmail</c> when
/// that was the address, and <c>RetryAfter</c> for a locked account.
/// </summary>
public sealed record AccountChange(
    AccountChangeResult Result, Account? Account = null, string? PreviousEmail = null, TimeSpan? RetryAfter = null);

public enum AccountChangeResult
{
    Changed,

    /// <summary>The current password is wrong.</summary>
    WrongPassword,

    /// <summary>
    /// The account is locked for a while after too many wrong passwords; this one was not checked. Unlike at login, the
    /// user is told: they are logged in or have a link of the account, so this does not reveal that it exists.
    /// </summary>
    Locked,

    InvalidEmail,

    /// <summary>Another account has this email address.</summary>
    EmailTaken,

    /// <summary>The new password has fewer than 12 characters.</summary>
    PasswordTooShort,

    /// <summary>The new password is on the list of commonly used passwords.</summary>
    PasswordTooCommon,

    /// <summary>The link that confirms a new address has expired, was used already or was replaced by a later one.</summary>
    InvalidLink,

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

    /// <summary>The password is right, but the account is to be deleted; see <see cref="PasswordCheck.DeletionDueAt"/> (ACC-09).</summary>
    DeletionScheduled,

    /// <summary>The password is right, but the address of the new account is not confirmed yet (ACC-02).</summary>
    NotConfirmed,
}

/// <summary>The result of a password check. <see cref="Account"/> is set only on success.</summary>
public sealed record PasswordCheck(PasswordCheckResult Result, Account? Account = null, DateTimeOffset? DeletionDueAt = null);

/// <summary>The result of a confirmation: the account once confirmed.</summary>
public sealed record Confirmation(ConfirmationResult Result, Account? Account = null);

public enum ConfirmationResult
{
    Confirmed,

    /// <summary>The link has expired, was used already, or belongs to no account that waits for it.</summary>
    InvalidLink,

    /// <summary>The link works, but the password is not the one chosen at sign-up.</summary>
    WrongPassword,
}
