using System.Text;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;

namespace AgFieldHub.WebApi;

/// <summary>The admin area: accounts (ACC-03, ACC-05, ACC-07). Admins see accounts, never other users' fields.</summary>
internal static class AdminEndpoints
{
    public static void MapAdminEndpoints(this RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/admin").WithTags("Admin").RequireAuthorization(WebApiServiceCollectionExtensions.AdminPolicy);

        admin.MapGet("/users", async Task<Ok<AdminUser[]>> (HttpContext context, IAccountStore accounts) =>
        {
            var you = WebApiUser.GetUserId(context);
            var list = await accounts.ListAsync(context.RequestAborted);
            return TypedResults.Ok(list.Select(account => new AdminUser(
                account.Id,
                account.Email,
                account.IsAdmin,
                account.DisabledAt,
                CreatedAt(account.Id),
                account.Devices,
                account.Id == you)).ToArray());
        });

        admin.MapPut("/users/{id:guid}/disabled", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, DisabledRequest request, HttpContext context, AccountAdministration administration) =>
        {
            if (id == WebApiUser.GetUserId(context))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.OwnAccount);
            }

            var result = request.Disabled
                ? await administration.DisableAsync(id, context.RequestAborted)
                : await administration.EnableAsync(id, context.RequestAborted);
            return ToResult(result);
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        admin.MapPut("/users/{id:guid}/admin", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, AdminRoleRequest request, HttpContext context, AccountAdministration administration) =>
        {
            if (id == WebApiUser.GetUserId(context))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.OwnAccount);
            }

            return ToResult(await administration.SetAdminAsync(id, request.IsAdmin, context.RequestAborted));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        // Without email, the admin passes the link on (ACC-05). It is shown once; a new one can be made at any time.
        admin.MapPost("/users/{id:guid}/password-reset-link", async Task<Results<Ok<LinkInfo>, NotFound>> (
            Guid id, HttpContext context, IAccountStore accounts, TimeProvider time) =>
        {
            var now = time.GetUtcNow();
            return await accounts.CreatePasswordResetTokenAsync(id, context.RequestAborted) is { } token
                ? TypedResults.Ok(new LinkInfo(PasswordResetLink(context, id, token), now + IAccountStore.PasswordResetLifetime))
                : TypedResults.NotFound();
        });
    }

    /// <summary>The address of the page that sets a new password. The token is encoded for use in an address.</summary>
    internal static string PasswordResetLink(HttpContext context, Guid id, string token) =>
        $"{Origin(context)}/reset-password?user={id}&token={WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}";

    /// <summary>The address of this server as the browser sees it; behind a trusted reverse proxy, the public one.</summary>
    internal static string Origin(HttpContext context) =>
        $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}";

    /// <summary>When an account was created: its id is a version 7 GUID, which begins with the time in milliseconds.</summary>
    private static DateTimeOffset CreatedAt(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _);
        var milliseconds = 0L;
        for (var i = 0; i < 6; i++)
        {
            milliseconds = (milliseconds << 8) | bytes[i];
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
    }

    private static Results<NoContent, NotFound, JsonHttpResult<ApiError>> ToResult(RoleChangeResult result) => result switch
    {
        RoleChangeResult.Changed or RoleChangeResult.Unchanged => TypedResults.NoContent(),
        RoleChangeResult.LastAdmin => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.LastAdmin),
        _ => TypedResults.NotFound(),
    };
}

/// <summary>An account in the admin area. <c>IsYou</c> marks the admin's own account, which cannot be disabled here.</summary>
public sealed record AdminUser(
    Guid Id, string Email, bool IsAdmin, DateTimeOffset? DisabledAt, DateTimeOffset CreatedAt, int Devices, bool IsYou);

public sealed record DisabledRequest(bool Disabled);

public sealed record AdminRoleRequest(bool IsAdmin);

/// <summary>A link to pass on, and until when it works.</summary>
public sealed record LinkInfo(string Link, DateTimeOffset ExpiresAt);
