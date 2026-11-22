using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>Accepting an invitation, without login (ACC-02, ACC-05). The token comes in the request body, not the address.</summary>
internal static class InvitationEndpoints
{
    public static void MapInvitationEndpoints(this RouteGroupBuilder api)
    {
        var invitation = api.MapGroup("/invitation").WithTags("Session");

        // What the invitation page shows: the address the account will have.
        invitation.MapPost("/lookup", async Task<Results<Ok<InvitationLookup>, JsonHttpResult<ApiError>>> (
            InvitationTokenRequest request, HttpContext context, Invitations invitations) =>
            await invitations.FindValidAsync(request.Token ?? string.Empty, context.RequestAborted) is { } found
                ? TypedResults.Ok(new InvitationLookup(found.Email, found.ExpiresAt))
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink))
            .ProducesProblems(StatusCodes.Status400BadRequest);

        invitation.MapPost("/accept", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            InvitationAcceptRequest request, HttpContext context, Invitations invitations) =>
        {
            if (request.Token is null || request.Password is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var acceptance = await invitations.AcceptAsync(request.Token, request.Password, context.RequestAborted);
            switch (acceptance.Creation)
            {
                case null:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
                case { Result: AccountCreationResult.Created, Account: { } account }:
                    var principal = WebApiUser.Create(account.Id);
                    await context.SignInAsync(
                        WebApiServiceCollectionExtensions.SessionScheme,
                        principal,
                        new AuthenticationProperties { IsPersistent = true });
                    Antiforgery.IssueToken(context, principal);
                    return TypedResults.Ok(new SessionInfo(AccountInfo.From(account), SetupRequired: false, SetupCodeRequired: false));
                case { Result: AccountCreationResult.EmailTaken }:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.EmailTaken);
                case { Result: AccountCreationResult.PasswordTooCommon }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooCommon);
                case { Result: AccountCreationResult.PasswordTooShort }:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.PasswordTooShort);
                default:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);
    }
}

public sealed record InvitationTokenRequest(string Token);

public sealed record InvitationLookup(string Email, DateTimeOffset ExpiresAt);

public sealed record InvitationAcceptRequest(string Token, string Password);
