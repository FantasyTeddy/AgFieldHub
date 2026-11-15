using System.Text.Json;

namespace AgFieldHub.Formats.AgShareJson;

internal static class AgShareJsonOptions
{
    /// <summary>
    /// Property names are read regardless of capitalisation and written as declared (PascalCase), like the
    /// client's models (API-10).
    /// </summary>
    public static readonly JsonSerializerOptions Value = new()
    {
        PropertyNameCaseInsensitive = true,
    };
}
