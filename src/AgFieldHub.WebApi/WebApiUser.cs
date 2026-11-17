using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace AgFieldHub.WebApi;

/// <summary>The logged-in user of the web interface.</summary>
internal static class WebApiUser
{
    /// <summary>The authentication property that holds the id of the current session.</summary>
    public const string SessionIdItem = "agfieldhub.session";

    public static Guid GetUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("The login has no user id."));

    public static Guid GetUserId(HttpContext context) => GetUserId(context.User);

    /// <summary>The id of the current session, or null if the request has none.</summary>
    public static async Task<Guid?> GetSessionIdAsync(HttpContext context)
    {
        var result = await context.AuthenticateAsync(WebApiServiceCollectionExtensions.SessionScheme);
        return result.Properties?.Items.TryGetValue(SessionIdItem, out var id) == true && Guid.TryParse(id, out var sessionId)
            ? sessionId
            : null;
    }

    public static ClaimsPrincipal Create(Guid userId) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            WebApiServiceCollectionExtensions.SessionScheme));
}
