using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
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
        api.MapGet("/farms", async Task<Ok<FarmInfo[]>> (HttpContext context, FarmOperations farms) =>
            TypedResults.Ok((await farms.ListAsync(WebApiUser.GetUserId(context), context.RequestAborted))
                .Select(row => new FarmInfo(row.Farm.Id, row.Farm.Name, row.Role))
                .ToArray()))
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
                .Select(person => new FarmMemberInfo(person.UserId, person.Name, person.Email, person.Role, person.UserId == access.UserId))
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

/// <summary>A member of a farm (FRM-02), as the other members see it.</summary>
public sealed record FarmMemberInfo(Guid UserId, string? Name, string Email, FarmRole Role, bool IsYou);

/// <summary>A farm the user is a member of. While no owner has given it a name, <c>Name</c> is null, and the web interface
/// calls it "My farm".</summary>
public sealed record FarmInfo(Guid Id, string? Name, FarmRole Role);
