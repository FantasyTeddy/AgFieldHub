using System.Text;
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
                    return TypedResults.Ok(new SessionInfo(AccountInfo.From(account), SetupRequired: false, SetupCodeRequired: false));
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

/// <summary>A new password, with the account and the token from the reset link.</summary>
public sealed record PasswordResetRequest(Guid UserId, string Token, string Password);
