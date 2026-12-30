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
    public static void MapFarmEndpoints(this RouteGroupBuilder farm) =>
        farm.MapPut("/name", async Task<Results<Ok<FarmInfo>, NotFound, JsonHttpResult<ApiError>>> (
            FarmNameRequest request, HttpContext context, FarmOperations farms) =>
        {
            var access = WebApiFarm.GetAccess(context);
            if (access.Role != FarmRole.Owner)
            {
                return Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.OwnerRequired);
            }

            if (Farm.NormaliseName(request.Name) is not { } name)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidName);
            }

            return await farms.RenameAsync(access, name, context.RequestAborted)
                ? TypedResults.Ok(new FarmInfo(access.FarmId, name, access.Role))
                : TypedResults.NotFound();
        })
            .WithTags("Farms")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
}

public sealed record FarmNameRequest(string Name);

/// <summary>A farm the user is a member of. While no owner has given it a name, <c>Name</c> is null, and the web interface
/// calls it "My farm".</summary>
public sealed record FarmInfo(Guid Id, string? Name, FarmRole Role);
