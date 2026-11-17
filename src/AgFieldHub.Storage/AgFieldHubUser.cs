using AgFieldHub.Core.Domain;
using Microsoft.AspNetCore.Identity;

namespace AgFieldHub.Storage;

/// <summary>A user account, managed by ASP.NET Core Identity (ADR-0018).</summary>
public sealed class AgFieldHubUser : IdentityUser<Guid>
{
    /// <summary>
    /// The language of the web interface (LANG-01), or null until the user chooses one. Until then, the web interface uses
    /// the browser's language.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>The unit system of the web interface (UI-09).</summary>
    public UnitSystem UnitSystem { get; set; }

    /// <summary>The colour scheme of the web interface.</summary>
    public ColorScheme ColorScheme { get; set; }

    public Account ToAccount() => new(Id, Email ?? string.Empty, Language, UnitSystem, ColorScheme);
}
