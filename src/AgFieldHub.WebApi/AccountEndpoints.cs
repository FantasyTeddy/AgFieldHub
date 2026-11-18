using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The settings of the logged-in user's account (UI-09).</summary>
internal static class AccountEndpoints
{
    public static void MapAccountEndpoints(this RouteGroupBuilder api)
    {
        var account = api.MapGroup("/account").WithTags("Account");

        // Language, unit system and colour scheme (LANG-01, LANG-03, UI-09).
        account.MapPut("/preferences", async Task<Results<Ok<AccountInfo>, JsonHttpResult<ApiError>, NotFound>> (
            PreferencesRequest request, HttpContext context, IAccountStore accounts) =>
        {
            if ((request.Language is not null && !Languages.IsSupported(request.Language)) || !Enum.IsDefined(request.UnitSystem)
                || !Enum.IsDefined(request.ColorScheme))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var updated = await accounts.SetPreferencesAsync(
                WebApiUser.GetUserId(context),
                new Preferences(request.Language, request.UnitSystem, request.ColorScheme),
                context.RequestAborted);
            return updated is null ? TypedResults.NotFound() : TypedResults.Ok(AccountInfo.From(updated));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);

        // The email address, which is also the login (UI-09). Other sessions stay (the user's decision).
        account.MapPut("/email", async Task<Results<Ok<AccountInfo>, JsonHttpResult<ApiError>, NotFound>> (
            EmailChangeRequest request, HttpContext context, IAccountStore accounts, LoginThrottle throttle) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.CurrentPassword))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var userId = WebApiUser.GetUserId(context);
            return await WithThrottleAsync(context, accounts, throttle, userId, () =>
                accounts.ChangeEmailAsync(userId, request.CurrentPassword, request.Email.Trim(), context.RequestAborted)) switch
            {
                { Problem: { } problem } => problem,
                { Change: { Result: AccountChangeResult.Changed, Account: { } changed } } => TypedResults.Ok(AccountInfo.From(changed)),
                { Change.Result: AccountChangeResult.EmailTaken } => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.EmailTaken),
                { Change.Result: AccountChangeResult.InvalidEmail } => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmail),
                { Change.Result: AccountChangeResult.WrongPassword } => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.WrongPassword),
                _ => TypedResults.NotFound(),
            };
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

        // The password (UI-09). All sessions of the account end; this browser continues with a new session (ADR-0018).
        account.MapPut("/password", async Task<Results<NoContent, JsonHttpResult<ApiError>, NotFound>> (
            PasswordChangeRequest request, HttpContext context, IAccountStore accounts, ISessionStore sessions, LoginThrottle throttle) =>
        {
            if (string.IsNullOrEmpty(request.CurrentPassword) || request.NewPassword is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var userId = WebApiUser.GetUserId(context);
            var outcome = await WithThrottleAsync(context, accounts, throttle, userId, () =>
                accounts.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, context.RequestAborted));
            switch (outcome)
            {
                case { Problem: { } problem }:
                    return problem;
                case { Change.Result: AccountChangeResult.Changed }:
                    // The password is changed now, so the sessions end even if the client has gone away meanwhile.
                    await sessions.RemoveAllOfUserAsync(userId, except: null, CancellationToken.None);
                    await SessionCookie.ReplaceAsync(context, WebApiUser.Create(userId));
                    return TypedResults.NoContent();
                case { Change.Result: AccountChangeResult.WrongPassword }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.WrongPassword);
                case { Change.Result: AccountChangeResult.PasswordTooShort }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooShort);
                case { Change.Result: AccountChangeResult.PasswordTooCommon }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooCommon);
                default:
                    return TypedResults.NotFound();
            }
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests);
    }

    /// <summary>
    /// Runs a change that checks the current password under the login throttle of the account (NFR-10), so that the settings
    /// cannot be used to guess the password faster than the login. A wrong password ends with a failure.
    /// </summary>
    private static async Task<(AccountChange? Change, JsonHttpResult<ApiError>? Problem)> WithThrottleAsync(
        HttpContext context, IAccountStore accounts, LoginThrottle throttle, Guid userId, Func<Task<AccountChange>> change)
    {
        if (await accounts.FindAsync(userId, context.RequestAborted) is not { } account)
        {
            return (new AccountChange(AccountChangeResult.NotFound), null);
        }

        var address = context.Connection.RemoteIpAddress;
        if (throttle.BeginAttempt(address, account.Email) is { } wait)
        {
            return (null, Problems.TooManyAttempts(context, wait));
        }

        var failed = true;
        try
        {
            var result = await change();
            failed = result.Result == AccountChangeResult.WrongPassword;
            return (result, null);
        }
        finally
        {
            throttle.EndAttempt(address, account.Email, failed);
        }
    }
}

/// <summary>A new email address, confirmed with the current password.</summary>
public sealed record EmailChangeRequest(string Email, string CurrentPassword);

/// <summary>A new password, confirmed with the current one.</summary>
public sealed record PasswordChangeRequest(string CurrentPassword, string NewPassword);

/// <summary>The display preferences. A null language keeps it unchosen, so that the browser's language is used.</summary>
public sealed record PreferencesRequest(string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme);
