using AgFieldHub.Core.Domain;
using Microsoft.AspNetCore.Identity;

namespace AgFieldHub.Storage;

/// <summary>A user account, managed by ASP.NET Core Identity (ADR-0018).</summary>
public sealed class AgFieldHubUser : IdentityUser<Guid>
{
    /// <summary>The name of the person, or null until they are asked for it (FRM-07). Set with <see cref="SetName"/>.</summary>
    public string? Name { get; private set; }

    /// <summary>The name in upper case, for the search regardless of letter case: SQLite knows only the case of ASCII letters.</summary>
    public string? NormalizedName { get; private set; }

    /// <summary>
    /// The language of the web interface (LANG-01), or null until the user chooses one. Until then, the web interface uses
    /// the browser's language.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>The unit system of the web interface (UI-09).</summary>
    public UnitSystem UnitSystem { get; set; }

    /// <summary>The colour scheme of the web interface.</summary>
    public ColorScheme ColorScheme { get; set; }

    /// <summary>Whether the user is an admin, who also manages the accounts and the server (ACC-03).</summary>
    public bool IsAdmin { get; set; }

    /// <summary>
    /// When an admin disabled the account, or null while it is active (ACC-07). A disabled user cannot log in and has no
    /// sessions. The devices of a farm are refused while none of its members has an active account. All data is kept.
    /// </summary>
    public DateTimeOffset? DisabledAt { get; set; }

    /// <summary>
    /// When the account is deleted for good, if its deletion was asked for (ACC-09). Until then it is locked like a disabled
    /// account, and the deletion can be cancelled.
    /// </summary>
    public DateTimeOffset? DeletionDueAt { get; set; }

    /// <summary>
    /// The account signed up while email was set up, and its address is not confirmed yet (ACC-02): it cannot log in until
    /// the link of the confirmation mail, or of a password reset, has been opened.
    /// </summary>
    public bool ConfirmationPending { get; set; }

    public void SetName(string name)
    {
        Name = Account.NormaliseName(name) ?? throw new ArgumentException("The name is empty or too long.", nameof(name));
        NormalizedName = Name.ToUpperInvariant();
    }

    /// <summary>Forgets the name, so that the person is asked for it.</summary>
    public void ClearName()
    {
        Name = null;
        NormalizedName = null;
    }

    public Account ToAccount() => new(Id, Email ?? string.Empty, Name, Language, UnitSystem, ColorScheme, IsAdmin);
}
