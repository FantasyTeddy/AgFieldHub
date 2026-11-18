using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The trash: moving fields to it, restoring them, and removing them permanently (DEL-01, DEL-03).</summary>
internal static class TrashEndpoints
{
    public static void MapTrashEndpoints(this RouteGroupBuilder api)
    {
        var trash = api.MapGroup("").WithTags("Trash");

        trash.MapGet("/trash", async Task<Ok<TrashItemInfo[]>> (HttpContext context, FieldViews views, DeviceOperations devices) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var deviceNames = (await devices.ListAsync(userId, context.RequestAborted)).ToDictionary(device => device.Id, device => device.Name);
            return TypedResults.Ok((await views.ListTrashAsync(userId, context.RequestAborted))
                .Select(item => new TrashItemInfo(
                    item.Field.Id,
                    item.State.Name,
                    BoundaryInfo.From(item.State.Boundary),
                    item.Area,
                    item.Field.TrashedAt!.Value,
                    item.Field.TrashedByDeviceId,
                    FieldDetailInfo.DeviceName(item.Field.TrashedByDeviceId, deviceNames)))
                .ToArray());
        });

        trash.MapPost("/fields/{id:guid}/trash", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, FieldUserOperations operations) =>
            Result(await operations.MoveToTrashAsync(WebApiUser.GetUserId(context), id, context.RequestAborted)))
            .ProducesProblems(StatusCodes.Status409Conflict);

        trash.MapPost("/fields/{id:guid}/restore-from-trash", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, FieldUserOperations operations) =>
            Result(await operations.RestoreFromTrashAsync(WebApiUser.GetUserId(context), id, context.RequestAborted)))
            .ProducesProblems(StatusCodes.Status409Conflict);

        // Only fields in the trash are removed permanently, so that removing always takes two steps, and only the trash entry
        // the user saw, given by when it was deleted (DEL-03).
        trash.MapDelete("/fields/{id:guid}", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, DateTimeOffset? trashedAt, HttpContext context, FieldUserOperations operations) =>
            // Optional in the binding, so that a request without it reaches the antiforgery check first.
            trashedAt is { } seen
                ? Result(await operations.DeletePermanentlyAsync(WebApiUser.GetUserId(context), id, seen, context.RequestAborted))
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest))
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        trash.MapPost("/trash/empty", async Task<Results<Ok<EmptiedTrashInfo>, JsonHttpResult<ApiError>>> (
            EmptyTrashRequest request, HttpContext context, FieldUserOperations operations) =>
        {
            if (request.Fields is not { Length: > 0 } fields || fields.Select(field => field.Id).Distinct().Count() != fields.Length)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            return TypedResults.Ok(new EmptiedTrashInfo(await operations.EmptyTrashAsync(
                WebApiUser.GetUserId(context),
                fields.ToDictionary(field => field.Id, field => field.TrashedAt),
                context.RequestAborted)));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }

    private static Results<NoContent, NotFound, JsonHttpResult<ApiError>> Result(TrashOutcome outcome) => outcome switch
    {
        TrashOutcome.Done => TypedResults.NoContent(),
        TrashOutcome.AlreadyInTrash => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FieldInTrash),
        TrashOutcome.NotInTrash => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.NotInTrash),
        TrashOutcome.TrashChanged => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.TrashChanged),
        _ => TypedResults.NotFound(),
    };
}

/// <summary>
/// A field in the trash, with who moved it there: a device, or the web interface if <c>TrashedByDeviceId</c> is null.
/// </summary>
public sealed record TrashItemInfo(
    Guid Id, string Name, BoundaryInfo? Boundary, double Area, DateTimeOffset TrashedAt, Guid? TrashedByDeviceId, string? TrashedByDeviceName);

/// <summary>A trash entry the user saw: the field and when it was deleted.</summary>
public sealed record SeenTrashItem(Guid Id, DateTimeOffset TrashedAt);

/// <summary>The trash entries the user saw; only these are removed.</summary>
public sealed record EmptyTrashRequest(SeenTrashItem[]? Fields);

/// <summary>How many fields were removed; fields restored meanwhile are left out.</summary>
public sealed record EmptiedTrashInfo(int Removed);
