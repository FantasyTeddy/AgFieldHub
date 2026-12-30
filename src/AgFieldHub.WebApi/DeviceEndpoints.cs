using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The farm's devices and their API keys (DEV-01 to DEV-05).</summary>
internal static class DeviceEndpoints
{
    /// <summary>How many of the fields it changed last a device shows.</summary>
    private const int LastChanges = 10;

    public static void MapDeviceEndpoints(this RouteGroupBuilder api)
    {
        var devices = api.MapGroup("/devices").WithTags("Devices");
        // Everyone in the farm sees the devices; owners manage them and their keys (FRM-02).

        devices.MapGet("", async Task<Ok<DeviceInfo[]>> (HttpContext context, DeviceOperations operations) =>
        {
            var farmId = WebApiFarm.GetId(context);
            var list = await operations.ListAsync(farmId, context.RequestAborted);
            var inHistory = await operations.ListInHistoryAsync(farmId, context.RequestAborted);
            // In the order of the overview.
            return TypedResults.Ok(list
                .OrderBy(device => device.Name, StringComparer.CurrentCulture)
                .Select(device => DeviceInfo.From(device, inHistory))
                .ToArray());
        });

        // Polled by the set-up wizard to confirm the first contact (DEV-02).
        devices.MapGet("{id:guid}", async Task<Results<Ok<DeviceInfo>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations) =>
        {
            var device = await operations.FindAsync(WebApiFarm.GetId(context), id, context.RequestAborted);
            return device is null ? TypedResults.NotFound() : TypedResults.Ok(await InfoAsync(device, operations, context));
        });

        // The fields the device changed last, each with the last change (DEV-06). An unknown device and one of another farm are the same to the caller.
        devices.MapGet("{id:guid}/activity", async Task<Results<Ok<ActivityInfo[]>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations, FieldViews views) =>
        {
            var farmId = WebApiFarm.GetId(context);
            var device = await operations.FindAsync(farmId, id, context.RequestAborted);
            if (device is null)
            {
                return TypedResults.NotFound();
            }

            var deviceNames = new Dictionary<Guid, string> { [device.Id] = device.Name };
            var activity = await views.ListLastChangesAsync(farmId, device.Id, LastChanges, context.RequestAborted);
            var people = await People.LoadAsync(context, activity.Select(entry => entry.Activity.UserId));
            return TypedResults.Ok(activity.Select(entry => ActivityInfo.From(entry, deviceNames, people)).ToArray());
        });

        // The key is in this response only; afterwards it cannot be shown again (DEV-05).
        devices.MapPost("", async Task<Results<Created<NewDeviceInfo>, JsonHttpResult<ApiError>>> (
            DeviceNameRequest request, HttpContext context, DeviceOperations operations) =>
        {
            var name = DeviceOperations.NormaliseName(request.Name);
            if (name is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidDeviceName);
            }

            var created = await operations.AddAsync(WebApiFarm.GetAccess(context), name, context.RequestAborted);
            return TypedResults.Created(
                $"{WebApiEndpoints.PathPrefix}/farms/{created.Device.FarmId}/devices/{created.Device.Id}",
                new NewDeviceInfo(await InfoAsync(created.Device, operations, context), created.ApiKey));
        })
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);

        devices.MapPut("{id:guid}/name", async Task<Results<Ok<DeviceInfo>, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, DeviceNameRequest request, HttpContext context, DeviceOperations operations) =>
        {
            var name = DeviceOperations.NormaliseName(request.Name);
            if (name is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidDeviceName);
            }

            var device = await operations.RenameAsync(WebApiFarm.GetAccess(context), id, name, context.RequestAborted);
            return device is null ? TypedResults.NotFound() : TypedResults.Ok(await InfoAsync(device, operations, context));
        })
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);

        devices.MapPost("{id:guid}/revoke", async Task<Results<Ok<DeviceInfo>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations) =>
        {
            var device = await operations.RevokeAsync(WebApiFarm.GetAccess(context), id, context.RequestAborted);
            return device is null ? TypedResults.NotFound() : TypedResults.Ok(await InfoAsync(device, operations, context));
        })
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);

        // Only a device that never sent anything (DEV-01): the history names every other one.
        devices.MapDelete("{id:guid}", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, DeviceOperations operations) =>
            await operations.DeleteAsync(WebApiFarm.GetAccess(context), id, context.RequestAborted) switch
            {
                DeviceDeletion.Deleted => TypedResults.NoContent(),
                DeviceDeletion.InHistory => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.DeviceInHistory),
                _ => TypedResults.NotFound(),
            })
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status409Conflict);

        // A new key replaces a lost one; the old key stops working (DEV-05).
        devices.MapPost("{id:guid}/key", async Task<Results<Ok<NewDeviceInfo>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations) =>
        {
            var replaced = await operations.ReplaceKeyAsync(WebApiFarm.GetAccess(context), id, context.RequestAborted);
            return replaced is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(new NewDeviceInfo(await InfoAsync(replaced.Device, operations, context), replaced.ApiKey));
        })
            .AddEndpointFilter(WebApiFarm.RequireOwnerAsync)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
    }

    private static async Task<DeviceInfo> InfoAsync(Device device, DeviceOperations operations, HttpContext context) =>
        DeviceInfo.From(device, await operations.ListInHistoryAsync(device.FarmId, context.RequestAborted));
}

public sealed record DeviceNameRequest(string Name);

/// <remarks><c>CanDelete</c>: the device never sent anything, so the history does not refer to it (DEV-01).</remarks>
public sealed record DeviceInfo(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSeenAt,
    DateTimeOffset? RevokedAt,
    bool CanDelete)
{
    public static DeviceInfo From(Device device, IReadOnlySet<Guid> inHistory) =>
        new(device.Id, device.Name, device.CreatedAt, device.LastSeenAt, device.RevokedAt, !inHistory.Contains(device.Id));
}

/// <summary>A device with its API key, which is shown only in this response (DEV-05).</summary>
public sealed record NewDeviceInfo(DeviceInfo Device, string ApiKey);
