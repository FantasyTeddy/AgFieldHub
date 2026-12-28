using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace AgFieldHub.WebApi;

/// <summary>
/// Gives the cookies of the web interface other names over HTTPS than over HTTP. Browsers neither send a secure cookie over
/// HTTP nor let an HTTP page replace it. With the same names, nobody could log in any more after going back from HTTPS to
/// HTTP at the same address. The prefix also makes browsers refuse such cookies from HTTP pages and other hosts.
/// </summary>
public static class SchemeCookies
{
    /// <summary>The prefix over HTTPS. Browsers require such cookies to be secure, without a domain and for all paths.</summary>
    public const string Prefix = "__Host-";

    /// <summary>
    /// Must come after the middleware that finds out whether the client uses HTTPS, and before everything that uses cookies.
    /// </summary>
    public static IApplicationBuilder UseSchemeCookies(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        if (context.Request.IsHttps)
        {
            context.Features.Set<IRequestCookiesFeature>(new RequestCookiesFeature(new RequestCookies(context.Request.Cookies)));
            context.Features.Set<IResponseCookiesFeature>(new ResponseCookiesFeature(new ResponseCookies(context.Response.Cookies)));
        }

        return next(context);
    });

    private sealed class ResponseCookiesFeature(IResponseCookies cookies) : IResponseCookiesFeature
    {
        public IResponseCookies Cookies => cookies;
    }

    /// <summary>Only the cookies with the prefix, under their names without it.</summary>
    private sealed class RequestCookies(IRequestCookieCollection cookies) : IRequestCookieCollection
    {
        public int Count => Keys.Count;

        public ICollection<string> Keys =>
            [.. cookies.Keys.Where(key => key.StartsWith(Prefix, StringComparison.Ordinal)).Select(key => key[Prefix.Length..])];

        public string? this[string key] => cookies[Prefix + key];

        public bool ContainsKey(string key) => cookies.ContainsKey(Prefix + key);

        public bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => cookies.TryGetValue(Prefix + key, out value);

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() =>
            Keys.Select(key => KeyValuePair.Create(key, this[key]!)).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class ResponseCookies(IResponseCookies cookies) : IResponseCookies
    {
        public void Append(string key, string value) => cookies.Append(Prefix + key, value);

        public void Append(string key, string value, CookieOptions options) => cookies.Append(Prefix + key, value, options);

        public void Delete(string key) => cookies.Delete(Prefix + key);

        public void Delete(string key, CookieOptions options) => cookies.Delete(Prefix + key, options);
    }
}
