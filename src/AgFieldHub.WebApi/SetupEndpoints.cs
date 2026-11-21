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
            if (throttle.WaitingTime(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            var outcome = await setup.SetUpAsync(
                request.Email, request.Password, request.Code, ServerItself.IsRequestFrom(context), context.RequestAborted);
            switch (outcome)
            {
                case { Result: SetupResult.SetUp, Account: { } account }:
                    var principal = WebApiUser.Create(account.Id);
                    await context.SignInAsync(
                        WebApiServiceCollectionExtensions.SessionScheme,
                        principal,
                        new AuthenticationProperties { IsPersistent = true });
                    Antiforgery.IssueToken(context, principal);
                    return TypedResults.Ok(new SessionInfo(AccountInfo.From(account), SetupRequired: false, SetupCodeRequired: false));
                case { Result: SetupResult.WrongCode }:
                    throttle.RecordFailure(source);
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

/// <summary>Whether a request comes from the server itself (ACC-01).</summary>
public static class ServerItself
{
    /// <summary>
    /// A request from the loopback address without any forwarding header. Behind a reverse proxy, even one on the same
    /// computer, every request comes from the loopback address; the headers show that it was forwarded, so the code is
    /// needed then. The trusted-proxy handling replaces the client address and moves the header to X-Original-For.
    /// </summary>
    public static bool IsRequestFrom(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } address
        && System.Net.IPAddress.IsLoopback(address)
        && !context.Request.Headers.ContainsKey("X-Forwarded-For")
        && !context.Request.Headers.ContainsKey("X-Original-For")
        && !context.Request.Headers.ContainsKey("Forwarded");
}
