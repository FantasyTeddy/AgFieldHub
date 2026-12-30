using System.Globalization;

namespace AgFieldHub.Core.Domain;

/// <summary>
/// A user account as the web interface sees it. The language is null until the user chooses one; the web interface then
/// uses the browser's language. An admin is a user who also manages the accounts and the server (ACC-03). The name is null
/// until the user is asked for it (FRM-07): the account is from version 0.9, or from the configuration or a command.
/// </summary>
public sealed record Account(
    Guid Id, string Email, string? Name, string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme, bool IsAdmin = false)
{
    public const int MaxNameLength = 100;

    /// <summary>
    /// The name of a person as it is stored: on one line, without surrounding white space and characters
    /// that turn the direction of the text after it. Null if it is empty, too long or
    /// has nothing to see.
    /// </summary>
    public static string? NormaliseName(string? name)
    {
        var words = string.Join(' ', string.Concat((name ?? string.Empty).Where(character => !TurnsDirection(character))).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return words.Length > MaxNameLength || words.Any(char.IsControl) || !words.Any(IsVisible) ? null : words;
    }

    /// <summary>Embeddings, overrides and isolates: they would also turn the sentence in which the name is shown.</summary>
    private static bool TurnsDirection(char character) => character is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    private static bool IsVisible(char character) =>
        character != ' ' && char.GetUnicodeCategory(character) != UnicodeCategory.Format;
}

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
