using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgFieldHub.WebApi;

/// <summary>The invitations of a farm, for its owners, and joining a farm with an account (FRM-03).</summary>
internal static partial class FarmInvitationEndpoints
{
    /// <summary>Behind the check of the farm. No answer tells whether an address has an account.</summary>
    public static void MapFarmInvitationEndpoints(this RouteGroupBuilder farm)
    {
        var invitations = farm.MapGroup("/invitations").WithTags("Farms").AddEndpointFilter(WebApiFarm.RequireOwnerAsync);

        invitations.MapGet("", async Task<Ok<FarmInvitationList>> (
            HttpContext context, FarmInvitations operations, EmailSetup email, TimeProvider time) =>
        {
            var now = time.GetUtcNow();
            var list = await operations.ListAsync(WebApiFarm.GetId(context), context.RequestAborted);
            return TypedResults.Ok(new FarmInvitationList(
                list.Select(invitation => FarmInvitationInfo.From(invitation, now)).ToArray(),
                ByEmail: (await email.GetAsync(context.RequestAborted)).EmailConfigured,
                NewAccounts: await operations.NewAccountsAllowedAsync(context.RequestAborted)));
        })
            .ProducesProblems(StatusCodes.Status403Forbidden);

        // As the invitations of admins: sent with email set up, otherwise the link is returned to pass on.
        invitations.MapPost("", async Task<Results<Ok<NewFarmInvitation>, JsonHttpResult<ApiError>>> (
            FarmInvitationRequest request, HttpContext context, FarmInvitations operations) =>
        {
            if (request.Role is not { } role || !Enum.IsDefined(role))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var outcome = await operations.InviteAsync(
                WebApiFarm.GetAccess(context), request.Email ?? string.Empty, role, request.FarmName, context.RequestAborted);
            return await ResultAsync(context, outcome, send: true);
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status409Conflict);

        invitations.MapPost("/{id:guid}/renew", async Task<Results<Ok<NewFarmInvitation>, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, FarmInvitations operations, bool? send) =>
            await ResultAsync(
                context, await operations.RenewAsync(WebApiFarm.GetAccess(context), id, context.RequestAborted), send ?? true))
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        invitations.MapDelete("/{id:guid}", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, FarmInvitations operations) =>
            await operations.CancelAsync(WebApiFarm.GetAccess(context), id, context.RequestAborted) is var result
                && result == FarmInvitationResult.Cancelled
                ? TypedResults.NoContent()
                : Problem(result))
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);
    }

    /// <summary>Behind the login, but not in a farm: the user is not a member yet.</summary>
    public static void MapJoinEndpoint(this RouteGroupBuilder api) =>
        api.MapPost("/invitation/join", async Task<Results<Ok<FarmInfo>, JsonHttpResult<ApiError>>> (
            InvitationTokenRequest request, HttpContext context, FarmInvitations operations) =>
            await operations.JoinAsync(request.Token ?? string.Empty, WebApiUser.GetUserId(context), context.RequestAborted) switch
            {
                { Result: FarmJoiningResult.Joined, Farm: { } farm, Role: var role } =>
                    TypedResults.Ok(new FarmInfo(farm.Id, farm.Name, role)),
                { Result: FarmJoiningResult.AlreadyMember } => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.AlreadyMember),
                _ => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLink),
            })
            .WithTags("Farms")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

    private static async Task<Results<Ok<NewFarmInvitation>, JsonHttpResult<ApiError>>> ResultAsync(
        HttpContext context, FarmInvitationOutcome outcome, bool send) =>
        outcome is { Invitation: { } invitation, Token: { } token }
            ? TypedResults.Ok(await DeliverAsync(context, invitation, token, outcome.FarmName!, send))
            : Problem(outcome.Result);

    private static JsonHttpResult<ApiError> Problem(FarmInvitationResult result) => result switch
    {
        FarmInvitationResult.InvalidEmail => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmail),
        FarmInvitationResult.InvalidFarmName => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidName),
        FarmInvitationResult.AlreadyMember => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.AlreadyMember),
        FarmInvitationResult.TooMany => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.TooManyInvitations),
        FarmInvitationResult.OwnerRequired => Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.OwnerRequired),
        _ => Problems.Create(StatusCodes.Status404NotFound, ProblemCode.InvitationGone),
    };

    /// <summary>
    /// Sends an invitation with email set up, unless <paramref name="send"/> is false. Returns the link when it was not sent, so that
    /// the owner passes it on. The reason of the mail server goes to the log: it is for the admin.
    /// </summary>
    private static async Task<NewFarmInvitation> DeliverAsync(
        HttpContext context, FarmInvitation invitation, string token, string farmName, bool send)
    {
        var services = context.RequestServices;
        var time = services.GetRequiredService<TimeProvider>();
        var info = FarmInvitationInfo.From(invitation, time.GetUtcNow());
        var server = await services.GetRequiredService<ServerAddress>().GetAsync(context.RequestAborted);
        // The address an owner's browser sees is good enough for a link shown there, but never sent to someone.
        var link = AdminEndpoints.InvitationLink(server ?? AdminEndpoints.Origin(context), token);
        var email = services.GetRequiredService<EmailSetup>();
        if (!send || server is null || !(await email.GetAsync(context.RequestAborted)).EmailConfigured)
        {
            return new NewFarmInvitation(info, link, InvitationDelivery.Link);
        }

        var userId = WebApiUser.GetUserId(context);
        if (!services.GetRequiredService<InvitationMailLimit>().TryAdd(userId))
        {
            return new NewFarmInvitation(info, link, InvitationDelivery.TooManyMails);
        }

        var owner = await services.GetRequiredService<IAccountStore>().FindAsync(userId, context.RequestAborted);
        var message = EmailTexts.FarmInvitationMail(
            invitation.Email, owner?.Name ?? "AgFieldHub", farmName, server, link, invitation.ExpiresAt, time.LocalTimeZone,
            // The language of the invited person is not known, and that of an account would show that there is one.
            await services.GetRequiredService<ServerLanguage>().GetAsync(context.RequestAborted));
        try
        {
            return await email.SendAsync(message, context.RequestAborted)
                ? new NewFarmInvitation(info, null, InvitationDelivery.Sent)
                : new NewFarmInvitation(info, link, InvitationDelivery.Link);
        }
        catch (EmailException exception)
        {
            LogNotSent(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(FarmInvitationEndpoints)), exception);
            return new NewFarmInvitation(info, link, InvitationDelivery.Failed);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An invitation to a farm could not be sent by email.")]
    private static partial void LogNotSent(ILogger logger, Exception exception);
}

/// <remarks>
/// <c>Role</c> can be null, so that a request without it is refused. <c>FarmName</c> is needed while the farm has no name.
/// </remarks>
public sealed record FarmInvitationRequest(string Email, FarmRole? Role, string? FarmName = null);

/// <summary>
/// The invitations of a farm; whether they are sent by email, and whether people without an account can join with them.
/// </summary>
public sealed record FarmInvitationList(FarmInvitationInfo[] Invitations, bool ByEmail, bool NewAccounts);

public sealed record FarmInvitationInfo(Guid Id, string Email, FarmRole Role, DateTimeOffset ExpiresAt, bool Expired)
{
    internal static FarmInvitationInfo From(FarmInvitation invitation, DateTimeOffset now) =>
        new(invitation.Id, invitation.Email, invitation.Role, invitation.ExpiresAt, invitation.ExpiresAt <= now);
}

/// <summary>A new invitation or a new link for one. The link is shown once, unless it was sent.</summary>
public sealed record NewFarmInvitation(FarmInvitationInfo Invitation, string? Link, InvitationDelivery Delivery);

/// <summary>What happened to the link of an invitation to a farm.</summary>
public enum InvitationDelivery
{
    /// <summary>It was sent by email.</summary>
    Sent,

    /// <summary>Email is not set up, or the owner asked for the link.</summary>
    Link,

    /// <summary>The email could not be sent.</summary>
    Failed,

    /// <summary>The user has had the highest number of invitations sent within a day.</summary>
    TooManyMails,
}
