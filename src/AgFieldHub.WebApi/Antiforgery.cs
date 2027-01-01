using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

/// <summary>
/// Protection against cross-site request forgery with ASP.NET Core's antiforgery tokens (ADR-0018). The server puts the
/// request token in a cookie that scripts can read; the web interface sends it back in a header with every request that
/// changes data. Pages of other sites can neither read the cookie nor set the header.
/// </summary>
internal static class Antiforgery
{
    public const string HeaderName = "X-XSRF-TOKEN";

    /// <summary>The cookie that holds the request token for the web interface. Over HTTPS, it has a prefix (<see cref="SchemeCookies"/>).</summary>
    public const string RequestTokenCookie = "XSRF-TOKEN";

    /// <summary>
    /// Issues a request token for the given user. Tokens are bound to the user, so a new one is needed after login and logout.
    /// </summary>
    public static void IssueToken(HttpContext context, ClaimsPrincipal user)
    {
        context.User = user;
        var tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
        context.Response.Cookies.Append(RequestTokenCookie, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            SameSite = SameSiteMode.Strict,
            Secure = context.Request.IsHttps,
            Path = "/",
        });
    }

    /// <summary>Rejects requests that change data without a valid token.</summary>
    public static async ValueTask<object?> ValidateAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var method = http.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return await next(context);
        }

        // ASP.NET Core would look for the token in a form, and read a whole file for a request that is refused.
        if (!http.Request.Headers.ContainsKey(HeaderName))
        {
            return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.Antiforgery);
        }

        // Tokens are bound to the user. Endpoints without a required login have no user yet, because the server has no
        // default authentication scheme.
        var login = await http.AuthenticateAsync(WebApiServiceCollectionExtensions.SessionScheme);
        if (login.Succeeded)
        {
            http.User = login.Principal;
        }

        if (!await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http))
        {
            return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.Antiforgery);
        }

        return await next(context);
    }
}
