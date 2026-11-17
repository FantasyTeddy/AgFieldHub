using System.Security.Claims;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>Login and logout of the web interface (ACC-04, ADR-0018).</summary>
internal static class SessionEndpoints
{
    public static void MapSessionEndpoints(this RouteGroupBuilder api)
    {
        var session = api.MapGroup("/session").WithTags("Session");

        // Tells the web interface who is logged in, and gives it an antiforgery token for its next requests.
        session.MapGet("", async Task<Ok<SessionInfo>> (HttpContext context, IAccountStore accounts) =>
        {
            var result = await context.AuthenticateAsync(WebApiServiceCollectionExtensions.SessionScheme);
            var account = result.Succeeded
                ? await accounts.FindAsync(WebApiUser.GetUserId(result.Principal), context.RequestAborted)
                : null;
            Antiforgery.IssueToken(context, account is null ? new ClaimsPrincipal(new ClaimsIdentity()) : result.Principal!);
            return TypedResults.Ok(new SessionInfo(account is null ? null : AccountInfo.From(account)));
        });

        session.MapPost("", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            LoginRequest request, HttpContext context, IAccountStore accounts, FailureThrottle throttle) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            // Repeated failures from one address are refused before the password is checked, so that neither waiting
            // nor sending requests in parallel lets an attacker try more passwords (NFR-10).
            var source = FailureSource(context);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            PasswordCheck check;
            var failed = true;
            try
            {
                check = await accounts.CheckPasswordAsync(request.Email.Trim(), request.Password, context.RequestAborted);
                failed = check.Result != PasswordCheckResult.Success;
            }
            finally
            {
                throttle.EndAttempt(source, failed);
            }

            if (check is not { Result: PasswordCheckResult.Success, Account: { } account })
            {
                // A locked account gives the same answer as a wrong password, so that the answer does not tell whether
                // an account exists.
                return Problems.Create(StatusCodes.Status401Unauthorized, ProblemCode.InvalidLogin);
            }

            var principal = WebApiUser.Create(account.Id);
            await context.SignInAsync(
                WebApiServiceCollectionExtensions.SessionScheme,
                principal,
                new AuthenticationProperties { IsPersistent = true });
            Antiforgery.IssueToken(context, principal);
            return TypedResults.Ok(new SessionInfo(AccountInfo.From(account)));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status429TooManyRequests);

        session.MapDelete("", async Task<NoContent> (HttpContext context) =>
        {
            await context.SignOutAsync(WebApiServiceCollectionExtensions.SessionScheme);
            Antiforgery.IssueToken(context, new ClaimsPrincipal(new ClaimsIdentity()));
            return TypedResults.NoContent();
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }

    /// <summary>The source of a failed login, for slowing down repeated failures.</summary>
    public static string FailureSource(HttpContext context) =>
        FailureThrottle.Source("login", context.Connection.RemoteIpAddress);
}

public sealed record LoginRequest(string Email, string Password);

/// <summary>The logged-in user, or null if nobody is logged in.</summary>
public sealed record SessionInfo(AccountInfo? Account);

public sealed record AccountInfo(Guid Id, string Email, string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme)
{
    public static AccountInfo From(Account account) =>
        new(account.Id, account.Email, account.Language, account.UnitSystem, account.ColorScheme);
}
