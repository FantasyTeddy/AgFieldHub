namespace AgFieldHub.Host;

/// <summary>Security headers of every response, and a warning about reverse proxies that are not trusted.</summary>
internal static partial class SecurityMiddleware
{
    /// <summary>
    /// Scripts, styles and fonts come only from AgFieldHub itself (NFR-13); map images also from the tile server. Even if
    /// text from a device were ever inserted as markup, no injected script could run. Inline styles are allowed because
    /// Mantine and Leaflet set them.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: https://tile.openstreetmap.org; connect-src 'self'; font-src 'self'; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";

            // The origin is still sent to other servers, as OpenStreetMap's tile usage policy requires.
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            return next(context);
        });

    /// <summary>
    /// Logs once if a request carries X-Forwarded-For although no proxy is trusted: AgFieldHub then probably runs behind a
    /// reverse proxy without AgFieldHub:TrustedProxies, so all clients share the proxy's address, for example for slowing
    /// down failed logins (NFR-10).
    /// </summary>
    public static IApplicationBuilder WarnAboutUntrustedProxies(this IApplicationBuilder app)
    {
        var warned = 0;
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("AgFieldHub.Host.ReverseProxy");
        return app.Use((context, next) =>
        {
            if (context.Request.Headers.ContainsKey("X-Forwarded-For") && Interlocked.Exchange(ref warned, 1) == 0)
            {
                LogUntrustedProxy(logger, context.Connection.RemoteIpAddress, AgFieldHubApplication.TrustedProxiesKey);
            }

            return next(context);
        });
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A request from {Address} carries X-Forwarded-For, but no reverse proxy is trusted. If AgFieldHub runs " +
            "behind a reverse proxy, add its address to {Setting}; otherwise all clients share the proxy's address.")]
    private static partial void LogUntrustedProxy(ILogger logger, System.Net.IPAddress? address, string setting);
}
