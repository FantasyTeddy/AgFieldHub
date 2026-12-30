using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgFieldHub.WebApi;

/// <summary>The settings of the logged-in user's account (UI-09).</summary>
internal static class AccountEndpoints
{
    /// <summary>The name of the person (FRM-07), also for an account that has none yet.</summary>
    public static void MapAccountNameEndpoint(this RouteGroupBuilder api) =>
        api.MapPut("/account/name", async Task<Results<Ok<AccountInfo>, JsonHttpResult<ApiError>, NotFound>> (
            NameRequest request, HttpContext context, IAccountStore accounts) =>
        {
            if (Account.NormaliseName(request.Name) is not { } name)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidName);
            }

            var updated = await accounts.SetNameAsync(WebApiUser.GetUserId(context), name, context.RequestAborted);
            return updated is null ? TypedResults.NotFound() : TypedResults.Ok(AccountInfo.From(updated));
        })
            .WithTags("Account")
            .ProducesProblems(StatusCodes.Status400BadRequest);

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

        // What happens to the farms, for the dialog that asks before (FRM-05).
        account.MapGet("/deletion", async Task<Ok<FarmAtDeletionInfo[]>> (HttpContext context, AccountDeletion deletion) =>
            TypedResults.Ok((await deletion.PreviewAsync(WebApiUser.GetUserId(context), context.RequestAborted))
                .Select(FarmAtDeletionInfo.From)
                .ToArray()));

        // Deleting the own account (ACC-09), after confirming the password: locked at once, deleted after 7 days. The session
        // ends; logging in again offers to cancel the deletion.
        account.MapPost("/deletion", async Task<Results<Ok<DeletionInfo>, JsonHttpResult<ApiError>, NotFound>> (
            DeletionRequest request, HttpContext context, IAccountStore accounts, LoginThrottle throttle, AccountDeletion deletion,
            IBackgroundMailer mailer, TimeProvider time) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var (verified, problem) = await WithThrottleAsync(context, accounts, throttle, userId, () =>
                accounts.VerifyPasswordAsync(userId, request.CurrentPassword ?? string.Empty, context.RequestAborted));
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

            var choices = request.Farms ?? [];
            if (choices.Any(choice => choice is null || (choice.NewOwner is null) == !choice.Delete))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var (result, dueAt) = await deletion.ScheduleOwnAsync(
                userId, [.. choices.Select(choice => new FarmChoice(choice.FarmId, choice.NewOwner))], context.RequestAborted);
            switch (result)
            {
                case AccountDeletionResult.LastAdmin:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.LastAdmin);
                case AccountDeletionResult.FarmsNeedChoice:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FarmsNeedChoice);
                case AccountDeletionResult.NotFound:
                    return TypedResults.NotFound();
                // Asked for twice at the same moment, for example in two tabs: the first one counts.
                case AccountDeletionResult.Unchanged:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.DeletionScheduled);
            }

            // First the one to the user: it is also the warning if someone else used the account, and those to the members of a large
            // farm would use up the limit.
            await DeletionMails.SendAsync(context, userId, dueAt!.Value, accounts, mailer, time, byAdmin: false);
            foreach (var choice in choices.Where(choice => choice.Delete))
            {
                await DeletionMails.SendToMembersAsync(context, choice.FarmId, userId, dueAt.Value);
            }

            await context.SignOutAsync(WebApiServiceCollectionExtensions.SessionScheme);
            Antiforgery.IssueToken(context, new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity()));
            return TypedResults.Ok(new DeletionInfo(dueAt.Value));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

        // The email address, which is also the login (UI-09). Other sessions stay. With email set up, a link sent to the new
        // address must be opened first: with a mistyped one, nobody could log in or reset the password any more.
        account.MapPut("/email", async Task<Results<Ok<EmailChangeResult>, JsonHttpResult<ApiError>, NotFound>> (
            EmailChangeRequest request, HttpContext context, IAccountStore accounts, LoginThrottle throttle,
            FailureThrottle attempts, ISettingsStore settings, ServerAddress address, ServerLanguage language, IBackgroundMailer mailer, TimeProvider time) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.CurrentPassword))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var userId = WebApiUser.GetUserId(context);
            var email = request.Email.Trim();

            // Every request counts, so that mails cannot be sent in bulk and addresses not be tried for whether they have an
            // account (NFR-10). A refused one must not clear the count.
            var source = FailureThrottle.Source("email-change", context.Connection.RemoteIpAddress);
            if (attempts.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            try
            {
                var server = (await settings.GetAsync(context.RequestAborted)).EmailConfigured
                    ? await address.GetAsync(context.RequestAborted)
                    : null;
                if (server is null)
                {
                    var (changed, tooMany) = await WithThrottleAsync(context, accounts, throttle, userId, () =>
                        accounts.ChangeEmailAsync(userId, request.CurrentPassword, email, context.RequestAborted));
                    return tooMany is not null ? tooMany
                        : changed is { Result: AccountChangeResult.Changed, Account: { } updated }
                            ? TypedResults.Ok(new EmailChangeResult(AccountInfo.From(updated), ConfirmationSent: false))
                        : EmailProblem(changed!.Result) is { } problem ? problem
                        : TypedResults.NotFound();
                }

                string? token = null;
                var (change, refused) = await WithThrottleAsync(context, accounts, throttle, userId, async () =>
                {
                    (var checkedChange, token) = await accounts.CreateEmailChangeTokenAsync(
                        userId, request.CurrentPassword, email, context.RequestAborted);
                    return checkedChange;
                });
                if (refused is not null)
                {
                    return refused;
                }

                if (change is not { Result: AccountChangeResult.Changed, Account: { } account } || token is null)
                {
                    return EmailProblem(change!.Result) is { } problem ? problem : TypedResults.NotFound();
                }

                // After "#", which the browser never sends to a server.
                var link = $"{server}/confirm-email#user={userId}&email={Uri.EscapeDataString(email)}"
                    + $"&token={WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}";
                mailer.Enqueue(EmailTexts.EmailChangeMail(
                    email, account.Email, server, link, time.GetUtcNow() + IAccountStore.PasswordResetLifetime, time.LocalTimeZone,
                    account.Language ?? await language.GetAsync(context.RequestAborted)));
                return TypedResults.Ok(new EmailChangeResult(AccountInfo.From(account), ConfirmationSent: true));
            }
            finally
            {
                attempts.EndAttempt(source, failed: true);
            }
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
                    await SessionCookie.LogInAsync(context, userId);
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

    /// <summary>The answer to a refused change of the email address; null if there is no such account.</summary>
    internal static JsonHttpResult<ApiError>? EmailProblem(AccountChangeResult result) => result switch
    {
        AccountChangeResult.EmailTaken => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.EmailTaken),
        AccountChangeResult.InvalidEmail => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmail),
        AccountChangeResult.WrongPassword => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.WrongPassword),
        AccountChangeResult.InvalidLink => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink),
        _ => null,
    };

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
            failed = result.Result is AccountChangeResult.WrongPassword or AccountChangeResult.Locked;
            return result is { Result: AccountChangeResult.Locked, RetryAfter: { } unlocked }
                ? (null, Problems.TooManyAttempts(context, unlocked))
                : (result, null);
        }
        finally
        {
            throttle.EndAttempt(address, account.Email, failed);
        }
    }
}

/// <summary>The account, with its new address or, if a link was sent to that address first, still with the present one.</summary>
public sealed record EmailChangeResult(AccountInfo Account, bool ConfirmationSent);

/// <summary>
/// The deletion of the own account, confirmed with the password (ACC-09), with a choice for each farm that would be without an owner.
/// The farms without other members are named as deleted, so that none is of which the user has not seen that.
/// </summary>
public sealed record DeletionRequest(string? CurrentPassword, FarmChoiceRequest[]? Farms = null);

/// <summary>Who becomes an owner of the farm, or that it is deleted with the account: one of the two.</summary>
public sealed record FarmChoiceRequest(Guid FarmId, Guid? NewOwner = null, bool Delete = false);

/// <summary>What happens to a farm when the user deletes their account. The candidates are set if it needs a new owner.</summary>
public sealed record FarmAtDeletionInfo(Guid Id, string? Name, FarmOutcome Outcome, DateTimeOffset? DeletionDueAt, CandidateInfo[] Candidates)
{
    internal static FarmAtDeletionInfo From(FarmAtDeletion farm) => new(
        farm.Farm.Id, farm.Farm.Name, farm.Outcome, farm.Farm.DeletionDueAt,
        [.. farm.Candidates.Select(person => new CandidateInfo(person.UserId, person.Name ?? person.Email))
            .OrderBy(person => person.Name, StringComparer.CurrentCulture)]);
}

/// <summary>A member who can become the owner of a farm.</summary>
public sealed record CandidateInfo(Guid UserId, string Name);

/// <summary>When an account will be deleted for good.</summary>
public sealed record DeletionInfo(DateTimeOffset DueAt);

/// <summary>The mails about the deletion of an account (ACC-09) or a farm (FRM-08).</summary>
internal static partial class DeletionMails
{
    /// <summary>With email set up and a stored server address, the mail goes out after the answer, in the account's
    /// language, or the server's if its user has not chosen one.</summary>
    public static async Task SendAsync(
        HttpContext context, Guid userId, DateTimeOffset dueAt, IAccountStore accounts, IBackgroundMailer mailer, TimeProvider time, bool byAdmin)
    {
        if (await context.RequestServices.GetRequiredService<ServerAddress>().GetAsync(CancellationToken.None) is { } server
            && await accounts.FindAsync(userId, CancellationToken.None) is { } account)
        {
            if (!(await context.RequestServices.GetRequiredService<ISettingsStore>().GetAsync(CancellationToken.None)).EmailConfigured)
            {
                return;
            }

            // An admin can delete many accounts in a day.
            var limit = context.RequestServices.GetRequiredService<DeletionMailLimit>();
            if (!limit.TryTell(userId) || !(byAdmin || limit.TryAdd(userId)))
            {
                LogAccountNotTold(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DeletionMails)), userId);
                return;
            }

            var language = account.Language
                ?? await context.RequestServices.GetRequiredService<ServerLanguage>().GetAsync(CancellationToken.None);
            var farms = await context.RequestServices.GetRequiredService<AccountDeletion>()
                .ListFarmsDeletedWithAsync(userId, CancellationToken.None);
            mailer.Enqueue(EmailTexts.DeletionMail(
                account.Email, server, dueAt, [.. farms.Select(farm => farm.Name)], time.LocalTimeZone, language));
        }
    }

    /// <summary>
    /// Tells the other members of a farm that an owner deleted it, each in their language. The deletion has happened already, so this
    /// goes on if the browser disconnects.
    /// </summary>
    public static async Task SendToMembersAsync(HttpContext context, Guid farmId, Guid deletedBy, DateTimeOffset dueAt)
    {
        var services = context.RequestServices;
        var farms = services.GetRequiredService<IFarmStore>();
        if (await services.GetRequiredService<ServerAddress>().GetAsync(CancellationToken.None) is not { } server
            || !(await services.GetRequiredService<ISettingsStore>().GetAsync(CancellationToken.None)).EmailConfigured
            || await farms.FindAsync(farmId, CancellationToken.None) is not { } farm)
        {
            return;
        }

        if (!services.GetRequiredService<DeletionMailLimit>().TryTell(farmId))
        {
            LogNotSent(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DeletionMails)), farmId);
            return;
        }

        var accounts = services.GetRequiredService<IAccountStore>();
        var timeZone = services.GetRequiredService<TimeProvider>().LocalTimeZone;
        var serverLanguage = await services.GetRequiredService<ServerLanguage>().GetAsync(CancellationToken.None);
        var members = await farms.ListMembersAsync(farmId, CancellationToken.None);
        var person = members.FirstOrDefault(member => member.UserId == deletedBy);
        foreach (var member in members.Where(member => member.UserId != deletedBy))
        {
            if (!services.GetRequiredService<DeletionMailLimit>().TryAdd(deletedBy))
            {
                LogNotSent(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DeletionMails)), farmId);
                return;
            }

            var language = (await accounts.FindAsync(member.UserId, CancellationToken.None))?.Language ?? serverLanguage;
            services.GetRequiredService<IBackgroundMailer>().Enqueue(EmailTexts.FarmDeletedMail(
                member.Email, person?.Name ?? person?.Email ?? "AgFieldHub", farm.Name, server, $"{server.TrimEnd('/')}/farms/{farmId}",
                dueAt, timeZone, language));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Not all members of the farm {FarmId} were told by email that it is to be deleted: too many such emails were sent within a day.")]
    private static partial void LogNotSent(ILogger logger, Guid farmId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The user of the account {UserId} was not told by email that it is to be deleted: too many such emails were sent within a day.")]
    private static partial void LogAccountNotTold(ILogger logger, Guid userId);
}

/// <summary>The name of the person.</summary>
public sealed record NameRequest(string Name);

/// <summary>A new email address, confirmed with the current password.</summary>
public sealed record EmailChangeRequest(string Email, string CurrentPassword);

/// <summary>A new password, confirmed with the current one.</summary>
public sealed record PasswordChangeRequest(string CurrentPassword, string NewPassword);

/// <summary>The display preferences. A null language keeps it unchosen, so that the browser's language is used.</summary>
public sealed record PreferencesRequest(string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme);
