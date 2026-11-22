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
            if (string.IsNullOrWhiteSpace(request.Email) || request.Password is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            // Every attempt counts per address, as a successful one too: after a few, the address waits longer each time
            // (NFR-10). This slows down creating many accounts, and finding out which addresses have one.
            var source = FailureThrottle.Source("registration", context.Connection.RemoteIpAddress);
            if (throttle.WaitingTime(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            var signUp = await registration.SignUpAsync(request.Email, request.Password, context.RequestAborted);
            if (signUp is null)
            {
                return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.RegistrationClosed);
            }

            throttle.RecordFailure(source);
            switch (signUp.Creation)
            {
                case { Result: AccountCreationResult.Created, Account: { } account } when signUp.ConfirmationPending:
                    await SendConfirmationAsync(context, account, request.Language, accounts, mailer, time);
                    return TypedResults.Ok(new RegistrationResult(null, ConfirmationSent: true));
                case { Result: AccountCreationResult.Created, Account: { } account }:
                    await SignInAsync(context, account);
                    return TypedResults.Ok(new RegistrationResult(SessionInfo.LoggedIn(account), ConfirmationSent: false));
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

        // The link of the confirmation mail: confirms the address and logs in.
        api.MapPost("/registration/confirm", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            ConfirmationRequest request, HttpContext context, IAccountStore accounts) =>
        {
            string token;
            try
            {
                token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token ?? string.Empty));
            }
            catch (FormatException)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
            }

            if (await accounts.ConfirmAsync(request.UserId, token, context.RequestAborted) is not { } account)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
            }

            await SignInAsync(context, account);
            return TypedResults.Ok(SessionInfo.LoggedIn(account));
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest);

        // A lost confirmation mail is sent again. As for a forgotten password, the answer is the same in every case, and
        // requests are slowed down per address.
        api.MapPost("/registration/confirmation", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            ConfirmationMailRequest request, HttpContext context, IAccountStore accounts, IBackgroundMailer mailer,
            FailureThrottle throttle, TimeProvider time) =>
        {
            var source = FailureThrottle.Source("confirmation", context.Connection.RemoteIpAddress);
            if (throttle.WaitingTime(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            throttle.RecordFailure(source);
            if (!string.IsNullOrWhiteSpace(request.Email)
                && await accounts.FindByEmailAsync(request.Email, context.RequestAborted) is { Disabled: false, Account: var account })
            {
                await SendConfirmationAsync(context, account, request.Language, accounts, mailer, time);
            }

            return TypedResults.NoContent();
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests);
    }

    private static async Task SignInAsync(HttpContext context, Account account)
    {
        var principal = WebApiUser.Create(account.Id);
        await context.SignInAsync(
            WebApiServiceCollectionExtensions.SessionScheme,
            principal,
            new AuthenticationProperties { IsPersistent = true });
        Antiforgery.IssueToken(context, principal);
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
public sealed record RegistrationRequest(string Email, string Password, string? Language = null);

/// <summary>Logged in at once, or a confirmation mail was sent first (with email set up).</summary>
public sealed record RegistrationResult(SessionInfo? Session, bool ConfirmationSent);

public sealed record ConfirmationRequest(Guid UserId, string Token);

public sealed record ConfirmationMailRequest(string Email, string? Language);
