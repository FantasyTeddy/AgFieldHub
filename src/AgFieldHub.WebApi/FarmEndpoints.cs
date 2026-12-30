using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The farms of the logged-in user (FRM-01, FRM-06).</summary>
internal static class FarmEndpoints
{
    public static void MapFarmListEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/farms", async Task<Ok<FarmInfo[]>> (HttpContext context, FarmOperations farms, IAccountStore accounts) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var result = new List<FarmInfo>();
            foreach (var (farm, role) in await farms.ListAsync(userId, context.RequestAborted))
            {
                FarmDeletionInfo? deletion = null;
                if (farm.DeletionDueAt is { } dueAt)
                {
                    var deletedBy = farm.DeletedBy is { } person ? await accounts.FindAsync(person, context.RequestAborted) : null;
                    // Who can cancel it. An owner whose account is to be deleted can, after cancelling that.
                    var owners = (await farms.ListMembersAsync(farm.Id, context.RequestAborted))
                        .Where(member => member is { Role: FarmRole.Owner, Account: not AccountState.Disabled })
                        .Select(member => member.Name ?? member.Email)
                        .Order(StringComparer.CurrentCulture);
                    deletion = new FarmDeletionInfo(
                        dueAt, dueAt - AccountDeletion.Period,
                        new PersonInfo(deletedBy?.Name ?? deletedBy?.Email, farm.DeletedBy == userId), [.. owners]);
                }

                result.Add(new FarmInfo(farm.Id, farm.Name, role, deletion));
            }

            return TypedResults.Ok(result.ToArray());
        })
            .WithTags("Farms");

        api.MapPost("/farms", async Task<Results<Created<FarmInfo>, JsonHttpResult<ApiError>>> (
            FarmNameRequest request, HttpContext context, FarmOperations farms) =>
        {
            if (Farm.NormaliseName(request.Name) is not { } name)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidName);
            }

            var farm = await farms.CreateAsync(WebApiUser.GetUserId(context), name, context.RequestAborted);
            return TypedResults.Created($"{WebApiEndpoints.PathPrefix}/farms/{farm.Id}", new FarmInfo(farm.Id, farm.Name, FarmRole.Owner));
        })
            .WithTags("Farms")
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }

    /// <summary>
    /// Deleting the farm and cancelling that (FRM-08), for owners: the only addresses of a farm that work while it is to be deleted.
    /// </summary>
    public static void MapFarmDeletionEndpoints(this RouteGroupBuilder farm)
    {
        var deletion = farm.MapGroup("/deletion").WithTags("Farms").AddEndpointFilter(WebApiFarm.RequireOwnerAsync);

        deletion.MapPost("", async Task<Results<Ok<DeletionInfo>, JsonHttpResult<ApiError>>> (HttpContext context, FarmDeletion farms) =>
        {
            var access = WebApiFarm.GetAccess(context);
            var (result, _, dueAt) = await farms.ScheduleAsync(access, context.RequestAborted);
            if (result == FarmDeletionResult.OwnerRequired)
            {
                return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.OwnerRequired);
            }

            // Asked for twice, for example by two owners: the first one counts, and the members are told once.
            if (result == FarmDeletionResult.Changed)
            {
                await DeletionMails.SendToMembersAsync(context, access.FarmId, access.UserId, dueAt!.Value);
            }

            return TypedResults.Ok(new DeletionInfo(dueAt!.Value));
        })
            .ProducesProblems(StatusCodes.Status403Forbidden);

        deletion.MapDelete("", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (HttpContext context, FarmDeletion farms) =>
            (await farms.CancelAsync(WebApiFarm.GetAccess(context), context.RequestAborted)).Result == FarmDeletionResult.OwnerRequired
                ? Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.OwnerRequired)
                : TypedResults.NoContent())
            .ProducesProblems(StatusCodes.Status403Forbidden);
    }

    /// <summary>The farm itself, behind the check of the farm.</summary>
    public static void MapFarmEndpoints(this RouteGroupBuilder farm)
    {
        farm.MapPut("/name", async Task<Results<Ok<FarmInfo>, NotFound, JsonHttpResult<ApiError>>> (
            FarmNameRequest request, HttpContext context, FarmOperations farms) =>
        {
            var access = WebApiFarm.GetAccess(context);
            if (Farm.NormaliseName(request.Name) is not { } name)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidName);
            }

            return await farms.RenameAsync(access, name, context.RequestAborted)
                ? TypedResults.Ok(new FarmInfo(access.FarmId, name, access.Role))
                : TypedResults.NotFound();
        })
            .WithTags("Farms")
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);

        farm.MapGet("/members", async Task<Ok<FarmMemberInfo[]>> (HttpContext context, FarmOperations farms) =>
        {
            var access = WebApiFarm.GetAccess(context);
            return TypedResults.Ok((await farms.ListMembersAsync(access.FarmId, context.RequestAborted))
                .OrderBy(person => person.Name ?? person.Email, StringComparer.CurrentCulture)
                .Select(person => new FarmMemberInfo(person.UserId, person.Name, person.Email, person.Role, person.UserId == access.UserId,
                    access.Role == FarmRole.Owner ? person.Account : null))
                .ToArray());
        })
            .WithTags("Farms");

        farm.MapPut("/members/{userId:guid}/role", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            Guid userId, FarmRoleRequest request, HttpContext context, FarmOperations farms) =>
            request.Role is { } role && Enum.IsDefined(role)
                ? Result(await farms.SetRoleAsync(WebApiFarm.GetAccess(context), userId, role, context.RequestAborted))
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest))
            .WithTags("Farms")
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(
                StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        // Owners remove others; everyone can leave (FRM-04), so the operation checks the role.
        farm.MapDelete("/members/{userId:guid}", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            Guid userId, HttpContext context, FarmOperations farms) =>
            Result(await farms.RemoveMemberAsync(WebApiFarm.GetAccess(context), userId, context.RequestAborted)))
            .WithTags("Farms")
            .ProducesProblems(
                StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);
    }

    private static Results<NoContent, JsonHttpResult<ApiError>> Result(MembershipChange change) => change switch
    {
        MembershipChange.Done => TypedResults.NoContent(),
        MembershipChange.LastOwner => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.LastOwner),
        MembershipChange.OwnerRequired => Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.OwnerRequired),
        _ => Problems.Create(StatusCodes.Status404NotFound, ProblemCode.NotAMember),
    };
}

public sealed record FarmNameRequest(string Name);

/// <remarks><c>Role</c> can be null, so that a request without it is refused and does not make anyone a member.</remarks>
public sealed record FarmRoleRequest(FarmRole? Role);

/// <summary>
/// A member of a farm (FRM-02), as the other members see it. Whether the account is locked is only for owners, who need to know why
/// another owner does not count.
/// </summary>
public sealed record FarmMemberInfo(Guid UserId, string? Name, string Email, FarmRole Role, bool IsYou, AccountState? Account);

/// <summary>A farm the user is a member of. While no owner has given it a name, <c>Name</c> is null, and the web interface
/// calls it "My farm". <c>Deletion</c> is set while the farm is to be deleted; nothing in it can be opened then.</summary>
public sealed record FarmInfo(Guid Id, string? Name, FarmRole Role, FarmDeletionInfo? Deletion = null);

/// <summary>
/// The deletion of a farm (FRM-08): when it happens, when and by whom it was asked for (without a name if that account is deleted),
/// and the owners, who can cancel it.
/// </summary>
public sealed record FarmDeletionInfo(DateTimeOffset DueAt, DateTimeOffset DeletedAt, PersonInfo DeletedBy, string[] Owners);
