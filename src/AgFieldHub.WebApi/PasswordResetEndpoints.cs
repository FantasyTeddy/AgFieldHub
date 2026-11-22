using System.Text;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;

namespace AgFieldHub.WebApi;

/// <summary>Setting a new password with a reset link (ACC-05). The user is logged in afterwards.</summary>
internal static class PasswordResetEndpoints
{
    public static void MapPasswordResetEndpoints(this RouteGroupBuilder api)
    {
        // A forgotten password (ACC-05): with email set up, a reset link goes to the address if it has an active account.
        // The answer is the same in every case and comes before the mail is sent, so that it tells nothing about accounts.
        api.MapPost("/password-reset/request", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            PasswordResetMailRequest request, HttpContext context, IAccountStore accounts, EmailSetup email,
            IBackgroundMailer mailer, FailureThrottle throttle, TimeProvider time, ServerAddress address) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmail);
            }

            // Every request counts per address, so that mails cannot be sent in bulk (NFR-10).
            // The attempt starts before the work, so that requests sent in parallel cannot all pass before one is counted.
            var source = FailureThrottle.Source("password-reset", context.Connection.RemoteIpAddress);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            try
            {
                await SendResetLinkAsync();
            }
            finally
            {
                throttle.EndAttempt(source, failed: true);
            }

            return TypedResults.NoContent();

            async Task SendResetLinkAsync()
            {
                // Only the stored address: the Host header of this anonymous request could lead the link to another site.
                if ((await email.GetAsync(context.RequestAborted)).EmailConfigured
                    && await address.GetAsync(context.RequestAborted) is { } server
                    && await accounts.FindByEmailAsync(request.Email, context.RequestAborted) is { Disabled: false, Account: var account }
                    && await accounts.CreatePasswordResetTokenAsync(account.Id, context.RequestAborted) is { } token)
                {
                    mailer.Enqueue(EmailTexts.PasswordResetMail(
                        account.Email,
                        server,
                        AdminEndpoints.PasswordResetLink(server, account.Id, token),
                        time.GetUtcNow() + IAccountStore.PasswordResetLifetime,
                        time.LocalTimeZone,
                        account.Language ?? request.Language));
                }
            }
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests);

        api.MapPost("/password-reset", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            PasswordResetRequest request, HttpContext context, IAccountStore accounts, ISessionStore sessions) =>
        {
            if (request.Token is null || request.Password is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            string token;
            try
            {
                token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
            }
            catch (FormatException)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
            }

            var reset = await accounts.ResetPasswordAsync(request.UserId, token, request.Password, context.RequestAborted);
            switch (reset)
            {
                case { Result: PasswordResetResult.Reset, Account: { } account }:
                    // As after a password change: every session of the account ends (ADR-0018). This browser gets a new one.
                    await sessions.RemoveAllOfUserAsync(account.Id, except: null, CancellationToken.None);
                    var principal = WebApiUser.Create(account.Id);
                    await context.SignInAsync(
                        WebApiServiceCollectionExtensions.SessionScheme,
                        principal,
                        new AuthenticationProperties { IsPersistent = true });
                    Antiforgery.IssueToken(context, principal);
                    return TypedResults.Ok(SessionInfo.LoggedIn(account));
                case { Result: PasswordResetResult.Disabled }:
                    return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.AccountDisabled);
                case { Result: PasswordResetResult.PasswordTooShort }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooShort);
                case { Result: PasswordResetResult.PasswordTooCommon }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooCommon);
                default:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
            }
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
    }
}

/// <summary>The address of a forgotten password, and the language of the page, for an account that has none chosen.</summary>
public sealed record PasswordResetMailRequest(string Email, string? Language);

/// <summary>A new password, with the account and the token from the reset link.</summary>
public sealed record PasswordResetRequest(Guid UserId, string Token, string Password);
