using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

/// <summary>Signing up without an invitation, while the admin allows it (ACC-02).</summary>
internal static class RegistrationEndpoints
{
    public static void MapRegistrationEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/registration", async Task<Results<Ok<RegistrationResult>, JsonHttpResult<ApiError>>> (
            RegistrationRequest request, HttpContext context, Registration registration, FailureThrottle throttle,
            IAccountStore accounts, IBackgroundMailer mailer, TimeProvider time) =>
        {
            if (Account.NormaliseName(request.Name) is not { } name)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidName);
            }

            if (string.IsNullOrWhiteSpace(request.Email) || request.Password is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            // Every attempt counts per address, as a successful one too: after a few, the address waits longer each time
            // (NFR-10). This slows down creating many accounts, and finding out which addresses have one.
            // The attempt starts before the work, so that requests sent in parallel cannot all pass before one is counted.
            var source = FailureThrottle.Source("registration", context.Connection.RemoteIpAddress);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            SignUp? signUp;
            try
            {
                signUp = await registration.SignUpAsync(request.Email, request.Password, name, context.RequestAborted);
            }
            finally
            {
                throttle.EndAttempt(source, failed: true);
            }

            if (signUp is null)
            {
                return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.RegistrationClosed);
            }

            switch (signUp.Creation)
            {
                case { Result: AccountCreationResult.Created, Account: { } account } when signUp.ConfirmationPending:
                    await SendConfirmationAsync(context, account, request.Language, accounts, mailer, time);
                    return TypedResults.Ok(new RegistrationResult(null, ConfirmationSent: true));
                case { Result: AccountCreationResult.Created, Account: { } account }:
                    await SessionCookie.LogInAsync(context, account.Id);
                    return TypedResults.Ok(new RegistrationResult(SessionInfo.LoggedIn(account), ConfirmationSent: false));
                case { Result: AccountCreationResult.EmailTaken } when signUp.ConfirmationPending:
                    // With email set up, the same answer as for a new address; the owner gets a mail instead (review of M4
                    // part 2). Without email, sign-up cannot hide it: there is no other way to tell the visitor.
                    await SendAccountExistsAsync(context, request.Email, request.Language, accounts, mailer);
                    return TypedResults.Ok(new RegistrationResult(null, ConfirmationSent: true));
                case { Result: AccountCreationResult.EmailTaken }:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.EmailTaken);
                case { Result: AccountCreationResult.InvalidEmail }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmail);
                case { Result: AccountCreationResult.PasswordTooCommon }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooCommon);
                default:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooShort);
            }
        })
            .WithTags("Session")
            .ProducesProblems(
                StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

        // The link of the confirmation mail, with the password chosen at sign-up: confirms the address and logs in. Only
        // whoever signed up knows the password, so the owner of an address someone else signed up with is not logged in to
        // that account (review of M4 part 2). Failed attempts are slowed down per address (NFR-10): a link that does not work
        // counts as well, or it would clear the count of wrong passwords.
        api.MapPost("/registration/confirm", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            ConfirmationRequest request, HttpContext context, IAccountStore accounts, FailureThrottle throttle) =>
        {
            if (DecodeToken(request.Token) is not { } token)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
            }

            var source = FailureThrottle.Source("confirm", context.Connection.RemoteIpAddress);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            Confirmation confirmation;
            var failed = true;
            try
            {
                confirmation = await accounts.ConfirmAsync(request.UserId, token, request.Password ?? string.Empty, context.RequestAborted);
                failed = confirmation.Result != ConfirmationResult.Confirmed;
            }
            finally
            {
                throttle.EndAttempt(source, failed);
            }

            switch (confirmation)
            {
                case { Result: ConfirmationResult.Confirmed, Account: { } account }:
                    await SessionCookie.LogInAsync(context, account.Id);
                    return TypedResults.Ok(SessionInfo.LoggedIn(account));
                case { Result: ConfirmationResult.WrongPassword }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.WrongPassword);
                default:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
            }
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests);

        // The link sent to a new address of an account (UI-09), with its password: changes the address and logs in. Whoever
        // gets a link sent to a mistyped address does not know the password.
        api.MapPost("/email-change/confirm", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            EmailChangeConfirmationRequest request, HttpContext context, IAccountStore accounts, FailureThrottle throttle,
            IBackgroundMailer mailer) =>
        {
            if (DecodeToken(request.Token) is not { } token || string.IsNullOrWhiteSpace(request.Email))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
            }

            var source = FailureThrottle.Source("confirm", context.Connection.RemoteIpAddress);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            AccountChange change;
            var failed = true;
            try
            {
                change = await accounts.ConfirmEmailChangeAsync(
                    request.UserId, request.Email, token, request.Password ?? string.Empty, context.RequestAborted);
                failed = change.Result != AccountChangeResult.Changed;
            }
            finally
            {
                throttle.EndAttempt(source, failed);
            }

            if (change is { Result: AccountChangeResult.Locked, RetryAfter: { } unlocked })
            {
                return Problems.TooManyAttempts(context, unlocked);
            }

            if (change is { Result: AccountChangeResult.Changed, Account: { } account, PreviousEmail: { } previous })
            {
                await SendEmailChangedAsync(context, previous, account, mailer);
                await SessionCookie.LogInAsync(context, account.Id);
                return TypedResults.Ok(SessionInfo.LoggedIn(account));
            }

            return AccountEndpoints.EmailProblem(change.Result) ?? Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

        // A lost confirmation mail is sent again. As for a forgotten password, the answer is the same in every case, and
        // requests are slowed down per address.
        api.MapPost("/registration/confirmation", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            ConfirmationMailRequest request, HttpContext context, IAccountStore accounts, IBackgroundMailer mailer,
            FailureThrottle throttle, TimeProvider time) =>
        {
            var source = FailureThrottle.Source("confirmation", context.Connection.RemoteIpAddress);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(request.Email)
                    && await accounts.FindByEmailAsync(request.Email, context.RequestAborted) is { Disabled: false, Account: var account })
                {
                    await SendConfirmationAsync(context, account, request.Language, accounts, mailer, time);
                }
            }
            finally
            {
                throttle.EndAttempt(source, failed: true);
            }

            return TypedResults.NoContent();
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests);
    }

    /// <summary>The token of a link; null if the link was changed or cut off.</summary>
    private static string? DecodeToken(string? token)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token ?? string.Empty));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Tells the owner of an address that someone tried to sign up with it; after the answer, from the queue.</summary>
    private static async Task SendAccountExistsAsync(
        HttpContext context, string email, string? language, IAccountStore accounts, IBackgroundMailer mailer)
    {
        if (await context.RequestServices.GetRequiredService<ServerAddress>().GetAsync(context.RequestAborted) is { } server
            && await accounts.FindByEmailAsync(email, context.RequestAborted) is { Disabled: false, Account: var account })
        {
            mailer.Enqueue(EmailTexts.AccountExistsMail(account.Email, server, account.Language ?? language));
        }
    }

    /// <summary>
    /// Tells the old address about the change, so that the owner learns of it if somebody else made it. The address is
    /// changed now, so the mail goes out even if the client has gone away meanwhile.
    /// </summary>
    private static async Task SendEmailChangedAsync(HttpContext context, string previous, Account account, IBackgroundMailer mailer)
    {
        // Only written differently, such as with other capitals: the mail would reach the same mailbox.
        if (string.Equals(previous, account.Email, StringComparison.OrdinalIgnoreCase)
            || await context.RequestServices.GetRequiredService<ServerAddress>().GetAsync(CancellationToken.None) is not { } server)
        {
            return;
        }

        var language = account.Language
            ?? await context.RequestServices.GetRequiredService<ServerLanguage>().GetAsync(CancellationToken.None);
        mailer.Enqueue(EmailTexts.EmailChangedMail(previous, account.Email, server, language));
    }

    /// <summary>
    /// Sends the confirmation mail, if the account still waits for one; after the answer, from the queue. The link uses only
    /// the stored server address: the Host header of this anonymous request could lead it to another site.
    /// </summary>
    private static async Task SendConfirmationAsync(
        HttpContext context, Account account, string? language, IAccountStore accounts, IBackgroundMailer mailer, TimeProvider time)
    {
        if (await context.RequestServices.GetRequiredService<ServerAddress>().GetAsync(context.RequestAborted) is not { } server
            || await accounts.CreateConfirmationTokenAsync(account.Id, context.RequestAborted) is not { } token)
        {
            return;
        }

        var link = $"{server}/confirm-email#user={account.Id}&token={WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}";
        mailer.Enqueue(EmailTexts.ConfirmationMail(
            account.Email, server, link, time.GetUtcNow() + IAccountStore.PasswordResetLifetime, time.LocalTimeZone,
            account.Language ?? language));
    }
}

/// <summary>A sign-up, with the language of the page for the confirmation mail.</summary>
public sealed record RegistrationRequest(string Name, string Email, string Password, string? Language = null);

/// <summary>Logged in at once, or a confirmation mail was sent first (with email set up).</summary>
public sealed record RegistrationResult(SessionInfo? Session, bool ConfirmationSent);

/// <summary>The account and token of the confirmation link, and the password chosen at sign-up.</summary>
public sealed record ConfirmationRequest(Guid UserId, string Token, string? Password);

/// <summary>The account, new address and token of the link that confirms a new address, and the password of the account.</summary>
public sealed record EmailChangeConfirmationRequest(Guid UserId, string Email, string Token, string? Password);

public sealed record ConfirmationMailRequest(string Email, string? Language);
