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
        session.MapGet("", async Task<Ok<SessionInfo>> (
            HttpContext context, IAccountStore accounts, ServerSetup setup, Registration registration, EmailSetup email) =>
        {
            var result = await context.AuthenticateAsync(WebApiServiceCollectionExtensions.SessionScheme);
            var account = result.Succeeded
                ? await accounts.FindAsync(WebApiUser.GetUserId(result.Principal), context.RequestAborted)
                : null;
            Antiforgery.IssueToken(context, account is null ? new ClaimsPrincipal(new ClaimsIdentity()) : result.Principal!);
            var setupRequired = await setup.IsRequiredAsync(context.RequestAborted);
            return TypedResults.Ok(new SessionInfo(
                account is null ? null : AccountInfo.From(account),
                setupRequired,
                RegistrationOpen: await registration.IsOpenAsync(context.RequestAborted),
                PasswordResetByEmail: (await email.GetAsync(context.RequestAborted)).EmailConfigured));
        });

        session.MapPost("", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            LoginRequest request, HttpContext context, IAccountStore accounts, LoginThrottle throttle, AccountDeletion deletion) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            // Repeated failures from one address are refused before the password is checked, so that neither waiting
            // nor sending requests in parallel lets an attacker try more passwords (NFR-10).
            var address = context.Connection.RemoteIpAddress;
            if (throttle.BeginAttempt(address, request.Email) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            PasswordCheck check;
            var failed = true;
            try
            {
                check = await accounts.CheckPasswordAsync(request.Email.Trim(), request.Password, context.RequestAborted);
                // The right password of a disabled account is no guess: counted, it would soon hide the reason behind
                // "too many attempts" (ACC-07).
                failed = check.Result is not (PasswordCheckResult.Success or PasswordCheckResult.Disabled or PasswordCheckResult.NotConfirmed
                    or PasswordCheckResult.DeletionScheduled);
            }
            finally
            {
                throttle.EndAttempt(address, request.Email, failed);
            }

            if (check.Result == PasswordCheckResult.Disabled)
            {
                return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.AccountDisabled);
            }

            if (check.Result == PasswordCheckResult.NotConfirmed)
            {
                return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.EmailNotConfirmed);
            }

            // The account is to be deleted: only with the right password is this said, and only then can the user cancel the
            // deletion and log in (ACC-09, user's choice in M4).
            if (check is { Result: PasswordCheckResult.DeletionScheduled, Account: { } scheduled, DeletionDueAt: { } dueAt })
            {
                if (!request.CancelDeletion)
                {
                    return Problems.DeletionScheduled(dueAt);
                }

                // Deleted by the daily run in the meantime: there is no account to log in to any more.
                if (await deletion.CancelAsync(scheduled.Id, context.RequestAborted) == RoleChangeResult.NotFound)
                {
                    return Problems.Create(StatusCodes.Status401Unauthorized, ProblemCode.InvalidLogin);
                }

                check = check with { Result = PasswordCheckResult.Success };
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
            return TypedResults.Ok(SessionInfo.LoggedIn(account));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        session.MapDelete("", async Task<NoContent> (HttpContext context) =>
        {
            await context.SignOutAsync(WebApiServiceCollectionExtensions.SessionScheme);
            Antiforgery.IssueToken(context, new ClaimsPrincipal(new ClaimsIdentity()));
            return TypedResults.NoContent();
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }

}

/// <summary>A login. With <c>CancelDeletion</c>, the deletion of the account is cancelled first (ACC-09).</summary>
public sealed record LoginRequest(string Email, string Password, bool CancelDeletion = false);

/// <summary>
/// The logged-in user, or null if nobody is logged in. Until AgFieldHub is set up, the web interface asks for the admin
/// account instead of a login, with the set-up code unless the request comes from the server itself (ACC-01). While
/// sign-up is open, the login page offers it (ACC-02); with email set up, a link for a forgotten password (ACC-05).
/// </summary>
public sealed record SessionInfo(
    AccountInfo? Account, bool SetupRequired, bool RegistrationOpen, bool PasswordResetByEmail)
{
    /// <summary>The answer to a login, sign-up or set-up. Whether sign-up is open matters only before a login.</summary>
    public static SessionInfo LoggedIn(Account account) =>
        new(AccountInfo.From(account), SetupRequired: false, RegistrationOpen: false, PasswordResetByEmail: false);
}

/// <summary>The logged-in account. <c>IsAdmin</c> shows the admin area in the account menu (ACC-07).</summary>
public sealed record AccountInfo(Guid Id, string Email, string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme, bool IsAdmin)
{
    public static AccountInfo From(Account account) =>
        new(account.Id, account.Email, account.Language, account.UnitSystem, account.ColorScheme, account.IsAdmin);
}
