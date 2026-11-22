using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>Signing up without an invitation, while the admin allows it (ACC-02).</summary>
internal static class RegistrationEndpoints
{
    public static void MapRegistrationEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/registration", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            RegistrationRequest request, HttpContext context, Registration registration, FailureThrottle throttle) =>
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

            var creation = await registration.SignUpAsync(request.Email, request.Password, context.RequestAborted);
            if (creation is not null)
            {
                throttle.RecordFailure(source);
            }

            switch (creation)
            {
                case null:
                    return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.RegistrationClosed);
                case { Result: AccountCreationResult.Created, Account: { } account }:
                    var principal = WebApiUser.Create(account.Id);
                    await context.SignInAsync(
                        WebApiServiceCollectionExtensions.SessionScheme,
                        principal,
                        new AuthenticationProperties { IsPersistent = true });
                    Antiforgery.IssueToken(context, principal);
                    return TypedResults.Ok(SessionInfo.LoggedIn(account));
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
    }
}

public sealed record RegistrationRequest(string Email, string Password);
