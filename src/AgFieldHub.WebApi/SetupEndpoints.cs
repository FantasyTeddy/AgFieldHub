using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>Creating the admin account on the first start (ACC-01).</summary>
internal static class SetupEndpoints
{
    public static void MapSetupEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/setup", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            SetupRequest request, HttpContext context, ServerSetup setup, FailureThrottle throttle) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || request.Password is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            // Wrong codes are slowed down per address, like invalid API keys (NFR-10).
            var source = FailureThrottle.Source("setup", context.Connection.RemoteIpAddress);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            SetupOutcome outcome;
            var failed = true;
            try
            {
                outcome = await setup.SetUpAsync(
                    request.Email, request.Password, request.Code, AdminEndpoints.Origin(context), BrowserLanguage.Of(context.Request),
                    context.RequestAborted);
                failed = outcome.Result == SetupResult.WrongCode;
            }
            finally
            {
                throttle.EndAttempt(source, failed);
            }

            switch (outcome)
            {
                case { Result: SetupResult.SetUp, Account: { } account }:
                    var principal = WebApiUser.Create(account.Id);
                    await context.SignInAsync(
                        WebApiServiceCollectionExtensions.SessionScheme,
                        principal,
                        new AuthenticationProperties { IsPersistent = true });
                    Antiforgery.IssueToken(context, principal);
                    return TypedResults.Ok(SessionInfo.LoggedIn(account));
                case { Result: SetupResult.WrongCode }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.WrongSetupCode);
                case { Result: SetupResult.AlreadySetUp }:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.AlreadySetUp);
                default:
                    return Problems.Create(StatusCodes.Status400BadRequest, outcome.Creation switch
                    {
                        AccountCreationResult.InvalidEmail => ProblemCode.InvalidEmail,
                        AccountCreationResult.EmailTaken => ProblemCode.EmailTaken,
                        AccountCreationResult.PasswordTooShort => ProblemCode.PasswordTooShort,
                        AccountCreationResult.PasswordTooCommon => ProblemCode.PasswordTooCommon,
                        _ => ProblemCode.InvalidRequest,
                    });
            }
        })
            .WithTags("Session")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);
    }
}

/// <summary>The admin account to create. The code is needed only from another computer than the server.</summary>
public sealed record SetupRequest(string Email, string Password, string? Code);
