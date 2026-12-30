using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>
/// Accepting an invitation of an admin, or of an owner to a farm, without login (ACC-02, ACC-05, FRM-03). The token comes in the
/// request body, not the address.
/// </summary>
internal static class InvitationEndpoints
{
    public static void MapInvitationEndpoints(this RouteGroupBuilder api)
    {
        var invitation = api.MapGroup("/invitation").WithTags("Session");

        // What the invitation page shows: the address the account will have, and the farm. It does not tell whether the address
        // has an account: without email, the owner who invites has the link.
        invitation.MapPost("/lookup", async Task<Results<Ok<InvitationLookup>, JsonHttpResult<ApiError>>> (
            InvitationTokenRequest request, HttpContext context, Invitations invitations, FarmInvitations farmInvitations) =>
        {
            var token = request.Token ?? string.Empty;
            if (await invitations.FindValidAsync(token, context.RequestAborted) is { } found)
            {
                return TypedResults.Ok(new InvitationLookup(found.Email, found.ExpiresAt, Farm: null));
            }

            var login = await context.AuthenticateAsync(WebApiServiceCollectionExtensions.SessionScheme);
            Guid? userId = login.Succeeded ? WebApiUser.GetUserId(login.Principal) : null;
            return await farmInvitations.FindValidAsync(token, userId, context.RequestAborted) is { } toFarm
                ? TypedResults.Ok(new InvitationLookup(
                    toFarm.Invitation.Email,
                    toFarm.Invitation.ExpiresAt,
                    new InvitedToFarm(
                        toFarm.FarmName, toFarm.Invitation.Role, toFarm.InviterName, toFarm.NewAccountsAllowed, toFarm.AlreadyMember)))
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);

        invitation.MapPost("/accept", async Task<Results<Ok<SessionInfo>, JsonHttpResult<ApiError>>> (
            InvitationAcceptRequest request, HttpContext context, Invitations invitations, FarmInvitations farmInvitations,
            FailureThrottle throttle) =>
        {
            if (request.Token is null || request.Password is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            if (Account.NormaliseName(request.Name) is not { } name)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidName);
            }

            // As for signing up, every attempt counts per address (NFR-10): an owner has the links of any addresses, and the answer
            // tells whether one has an account.
            var source = FailureThrottle.Source("invitation", context.Connection.RemoteIpAddress);
            if (throttle.BeginAttempt(source) is { } wait)
            {
                return Problems.TooManyAttempts(context, wait);
            }

            InvitationAcceptance acceptance;
            try
            {
                acceptance = await invitations.AcceptAsync(request.Token, request.Password, name, context.RequestAborted);
                if (acceptance.Creation is null
                    && await farmInvitations.AcceptAsync(request.Token, request.Password, name, context.RequestAborted) is { } toFarm)
                {
                    if (toFarm.Creation is null)
                    {
                        return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.RegistrationClosed);
                    }

                    acceptance = new InvitationAcceptance(toFarm.Creation);
                }
            }
            finally
            {
                throttle.EndAttempt(source, failed: true);
            }

            switch (acceptance.Creation)
            {
                case null:
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink);
                case { Result: AccountCreationResult.Created, Account: { } account }:
                    await SessionCookie.LogInAsync(context, account.Id);
                    return TypedResults.Ok(SessionInfo.LoggedIn(account));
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
            .ProducesProblems(
                StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);
    }
}

public sealed record InvitationTokenRequest(string Token);

/// <summary>What a link is for: an account with the address, or with <c>Farm</c> joining a farm.</summary>
public sealed record InvitationLookup(string Email, DateTimeOffset ExpiresAt, InvitedToFarm? Farm);

/// <summary>
/// The farm of an invitation. <c>InviterName</c> is null if that account has no name. Without <c>NewAccounts</c>, only someone who
/// has an account can join. <c>AlreadyMember</c> is about the user who is logged in.
/// </summary>
public sealed record InvitedToFarm(string? Name, FarmRole Role, string? InviterName, bool NewAccounts, bool AlreadyMember);

public sealed record InvitationAcceptRequest(string Token, string Name, string Password);
