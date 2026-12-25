using AgFieldHub.Core.Domain;
using Microsoft.AspNetCore.Http;

namespace AgFieldHub.WebApi;

/// <summary>The language of a browser, by the same rule as the web interface before login (LANG-01).</summary>
internal static class BrowserLanguage
{
    /// <summary>The first language the browser prefers that AgFieldHub has, or English.</summary>
    public static string Of(HttpRequest request) =>
        request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(language => language.Quality ?? 1)
            .Select(language => language.Value.ToString().Split('-')[0].ToLowerInvariant())
            .FirstOrDefault(Languages.IsSupported) ?? Languages.English;
}
