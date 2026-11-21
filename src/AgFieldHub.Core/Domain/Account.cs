namespace AgFieldHub.Core.Domain;

/// <summary>
/// A user account as the web interface sees it. The language is null until the user chooses one; the web interface then
/// uses the browser's language. An admin is a user who also manages the accounts and the server (ACC-03).
/// </summary>
public sealed record Account(Guid Id, string Email, string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme, bool IsAdmin = false);

/// <summary>The unit system in which the web interface shows lengths and areas (UI-09, LANG-03).</summary>
public enum UnitSystem
{
    Metric,
    Imperial,
}

/// <summary>The colour scheme of the web interface. Automatic follows the device's setting.</summary>
public enum ColorScheme
{
    Auto,
    Light,
    Dark,
}

/// <summary>The languages of the web interface (ADR-0010).</summary>
public static class Languages
{
    public const string English = "en";

    public const string German = "de";

    public static IReadOnlyList<string> All { get; } = [English, German];

    public static bool IsSupported(string language) => All.Contains(language);
}
