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
            var farmId = WebApiFarm.GetId(context);
            var deviceNames = (await devices.ListAsync(farmId, context.RequestAborted)).ToDictionary(device => device.Id, device => device.Name);
            var items = await views.ListTrashAsync(farmId, context.RequestAborted);
            var people = await People.LoadAsync(context, items.Select(item => item.TrashedByUserId));
            return TypedResults.Ok(items
                .Select(item => new TrashItemInfo(
                    item.Field.Id,
                    item.State.Name,
                    BoundaryInfo.From(item.State.Boundary),
                    item.Area,
                    item.Field.TrashedAt!.Value,
                    item.Field.TrashedByDeviceId,
                    FieldDetailInfo.DeviceName(item.Field.TrashedByDeviceId, deviceNames),
                    people.Find(item.TrashedByUserId)))
                .ToArray());
        });

        trash.MapPost("/fields/{id:guid}/trash", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, FieldUserOperations operations) =>
            Result(await operations.MoveToTrashAsync(WebApiFarm.GetAccess(context), id, context.RequestAborted)))
            .ProducesProblems(StatusCodes.Status409Conflict);

        trash.MapPost("/fields/{id:guid}/restore-from-trash", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, FieldUserOperations operations) =>
            Result(await operations.RestoreFromTrashAsync(WebApiFarm.GetAccess(context), id, context.RequestAborted)))
            .ProducesProblems(StatusCodes.Status409Conflict);

        // Only owners remove fields permanently (FRM-02), and only fields in the trash, so that removing always takes two steps, and only the trash entry
        // the user saw, given by when it was deleted (DEL-03).
        trash.MapDelete("/fields/{id:guid}", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, DateTimeOffset? trashedAt, HttpContext context, FieldUserOperations operations) =>
            // Optional in the binding, so that a request without it reaches the antiforgery check first.
            trashedAt is { } seen
                ? Result(await operations.DeletePermanentlyAsync(WebApiFarm.GetAccess(context), id, seen, context.RequestAborted))
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest))
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status409Conflict);

        trash.MapPost("/trash/empty", async Task<Results<Ok<EmptiedTrashInfo>, JsonHttpResult<ApiError>>> (
            EmptyTrashRequest request, HttpContext context, FieldUserOperations operations) =>
        {
            if (request.Fields is not { Length: > 0 } fields || fields.Select(field => field.Id).Distinct().Count() != fields.Length)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            return TypedResults.Ok(new EmptiedTrashInfo(await operations.EmptyTrashAsync(
                WebApiFarm.GetAccess(context),
                fields.ToDictionary(field => field.Id, field => field.TrashedAt),
                context.RequestAborted)));
        })
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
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
/// A field in the trash, with who moved it there: a device, or a person in the web interface. Both are null
/// if it was deleted there and nothing says by whom.
/// </summary>
public sealed record TrashItemInfo(
    Guid Id, string Name, BoundaryInfo? Boundary, double Area, DateTimeOffset TrashedAt, Guid? TrashedByDeviceId, string? TrashedByDeviceName,
    PersonInfo? TrashedBy);

/// <summary>A trash entry the user saw: the field and when it was deleted.</summary>
public sealed record SeenTrashItem(Guid Id, DateTimeOffset TrashedAt);

/// <summary>The trash entries the user saw; only these are removed.</summary>
public sealed record EmptyTrashRequest(SeenTrashItem[]? Fields);

/// <summary>How many fields were removed; fields restored meanwhile are left out.</summary>
public sealed record EmptiedTrashInfo(int Removed);
