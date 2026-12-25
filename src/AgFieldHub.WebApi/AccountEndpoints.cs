using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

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

        // Deleting the own account (ACC-09), after confirming the password: locked at once, deleted after 7 days. The session
        // ends; logging in again offers to cancel the deletion.
        account.MapPost("/deletion", async Task<Results<Ok<DeletionInfo>, JsonHttpResult<ApiError>, NotFound>> (
            DeletionRequest request, HttpContext context, IAccountStore accounts, LoginThrottle throttle, AccountDeletion deletion,
            IBackgroundMailer mailer, TimeProvider time) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var (verified, problem) = await WithThrottleAsync(context, accounts, throttle, userId, async () =>
                await accounts.VerifyPasswordAsync(userId, request.CurrentPassword ?? string.Empty, context.RequestAborted)
                    ? new AccountChange(AccountChangeResult.Changed)
                    : new AccountChange(AccountChangeResult.WrongPassword));
            if (problem is not null)
            {
                return problem;
            }

            switch (verified)
            {
                case { Result: AccountChangeResult.WrongPassword }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.WrongPassword);
                case { Result: AccountChangeResult.NotFound }:
                    return TypedResults.NotFound();
            }

            var (result, dueAt) = await deletion.ScheduleAsync(userId, context.RequestAborted);
            switch (result)
            {
                case RoleChangeResult.LastAdmin:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.LastAdmin);
                case RoleChangeResult.NotFound:
                    return TypedResults.NotFound();
                // Asked for twice at the same moment, for example in two tabs: the first one counts.
                case RoleChangeResult.Unchanged:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.DeletionScheduled);
            }

            await DeletionMails.SendAsync(context, userId, dueAt!.Value, accounts, mailer, time);
            await context.SignOutAsync(WebApiServiceCollectionExtensions.SessionScheme);
            Antiforgery.IssueToken(context, new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity()));
            return TypedResults.Ok(new DeletionInfo(dueAt.Value));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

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

/// <summary>The deletion of the own account, confirmed with the password (ACC-09).</summary>
public sealed record DeletionRequest(string? CurrentPassword);

/// <summary>When an account will be deleted for good.</summary>
public sealed record DeletionInfo(DateTimeOffset DueAt);

/// <summary>The mail that tells an account about its deletion (ACC-09, user's choice in M4).</summary>
internal static class DeletionMails
{
    /// <summary>With email set up and a stored server address, the mail goes out after the answer, in the account's
    /// language, or the server's if its user has not chosen one.</summary>
    public static async Task SendAsync(
        HttpContext context, Guid userId, DateTimeOffset dueAt, IAccountStore accounts, IBackgroundMailer mailer, TimeProvider time)
    {
        if (await context.RequestServices.GetRequiredService<ServerAddress>().GetAsync(context.RequestAborted) is { } server
            && await accounts.FindAsync(userId, context.RequestAborted) is { } account)
        {
            // Without email set up, the queue sends nothing.
            var language = account.Language
                ?? await context.RequestServices.GetRequiredService<ServerLanguage>().GetAsync(context.RequestAborted);
            mailer.Enqueue(EmailTexts.DeletionMail(account.Email, server, dueAt, time.LocalTimeZone, language));
        }
    }
}

/// <summary>A new email address, confirmed with the current password.</summary>
public sealed record EmailChangeRequest(string Email, string CurrentPassword);

/// <summary>A new password, confirmed with the current one.</summary>
public sealed record PasswordChangeRequest(string CurrentPassword, string NewPassword);

/// <summary>The display preferences. A null language keeps it unchosen, so that the browser's language is used.</summary>
public sealed record PreferencesRequest(string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme);
