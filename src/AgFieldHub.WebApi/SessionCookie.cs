using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgFieldHub.WebApi;

/// <summary>Logs the browser of the current request in. Every login goes through here.</summary>
internal static class SessionCookie
{
    /// <summary>
    /// Ends the session the browser has, if any, and logs the user in with a new one. A copy of the old session cookie no
    /// longer works (ADR-0018), and on a shared computer, the new session belongs to the new user, not to the one before.
    /// </summary>
    /// <remarks>
    /// The cookie handler of a request remembers the session it read from the cookie; signing in through it would only
    /// renew that session under its old id. So the request's session is signed out, which also keeps that handler from
    /// renewing it when the response starts, and a new handler, which has read no session, stores a new one.
    /// </remarks>
    public static async Task LogInAsync(HttpContext context, Guid userId)
    {
        var principal = WebApiUser.Create(userId);
        await context.SignOutAsync(WebApiServiceCollectionExtensions.SessionScheme);

        var services = context.RequestServices;
        var scheme = await services.GetRequiredService<IAuthenticationSchemeProvider>()
                .GetSchemeAsync(WebApiServiceCollectionExtensions.SessionScheme)
            ?? throw new InvalidOperationException("The session scheme is not registered.");
        var handler = new CookieAuthenticationHandler(
            services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>(),
            services.GetRequiredService<ILoggerFactory>(),
            services.GetRequiredService<UrlEncoder>());
        await handler.InitializeAsync(scheme, context);
        await handler.SignInAsync(principal, new AuthenticationProperties { IsPersistent = true });
        Antiforgery.IssueToken(context, principal);
    }
}
