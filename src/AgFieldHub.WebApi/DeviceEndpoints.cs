using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The user's devices and their API keys (DEV-01 to DEV-05).</summary>
internal static class DeviceEndpoints
{
    /// <summary>How many of its last changes a device shows.</summary>
    private const int LastChanges = 10;

    public static void MapDeviceEndpoints(this RouteGroupBuilder api)
    {
        var devices = api.MapGroup("/devices").WithTags("Devices");

        devices.MapGet("", async Task<Ok<DeviceInfo[]>> (HttpContext context, DeviceOperations operations) =>
        {
            var list = await operations.ListAsync(WebApiUser.GetUserId(context), context.RequestAborted);
            return TypedResults.Ok(list.Select(DeviceInfo.From).ToArray());
        });

        // Polled by the set-up wizard to confirm the first contact (DEV-02).
        devices.MapGet("{id:guid}", async Task<Results<Ok<DeviceInfo>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations) =>
        {
            var device = await operations.FindAsync(WebApiUser.GetUserId(context), id, context.RequestAborted);
            return device is null ? TypedResults.NotFound() : TypedResults.Ok(DeviceInfo.From(device));
        });

        // What the device did last (DEV-06). An unknown device and one of another user are the same to the caller.
        devices.MapGet("{id:guid}/activity", async Task<Results<Ok<ActivityInfo[]>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations, FieldViews views) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var device = await operations.FindAsync(userId, id, context.RequestAborted);
            if (device is null)
            {
                return TypedResults.NotFound();
            }

            var deviceNames = new Dictionary<Guid, string> { [device.Id] = device.Name };
            var activity = await views.ListDeviceActivityAsync(userId, device.Id, LastChanges, context.RequestAborted);
            return TypedResults.Ok(activity.Select(entry => ActivityInfo.From(entry, deviceNames)).ToArray());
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

            var created = await operations.AddAsync(WebApiUser.GetUserId(context), name, context.RequestAborted);
            return TypedResults.Created(
                $"{WebApiEndpoints.PathPrefix}/devices/{created.Device.Id}",
                new NewDeviceInfo(DeviceInfo.From(created.Device), created.ApiKey));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);

        devices.MapPut("{id:guid}/name", async Task<Results<Ok<DeviceInfo>, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, DeviceNameRequest request, HttpContext context, DeviceOperations operations) =>
        {
            var name = DeviceOperations.NormaliseName(request.Name);
            if (name is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidDeviceName);
            }

            var device = await operations.RenameAsync(WebApiUser.GetUserId(context), id, name, context.RequestAborted);
            return device is null ? TypedResults.NotFound() : TypedResults.Ok(DeviceInfo.From(device));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);

        devices.MapPost("{id:guid}/revoke", async Task<Results<Ok<DeviceInfo>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations) =>
        {
            var device = await operations.RevokeAsync(WebApiUser.GetUserId(context), id, context.RequestAborted);
            return device is null ? TypedResults.NotFound() : TypedResults.Ok(DeviceInfo.From(device));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);

        // A new key replaces a lost one; the old key stops working (DEV-05).
        devices.MapPost("{id:guid}/key", async Task<Results<Ok<NewDeviceInfo>, NotFound>> (
            Guid id, HttpContext context, DeviceOperations operations) =>
        {
            var replaced = await operations.ReplaceKeyAsync(WebApiUser.GetUserId(context), id, context.RequestAborted);
            return replaced is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(new NewDeviceInfo(DeviceInfo.From(replaced.Device), replaced.ApiKey));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }
}

public sealed record DeviceNameRequest(string Name);

public sealed record DeviceInfo(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSeenAt,
    DateTimeOffset? RevokedAt)
{
    public static DeviceInfo From(Device device) =>
        new(device.Id, device.Name, device.CreatedAt, device.LastSeenAt, device.RevokedAt);
}

/// <summary>A device with its API key, which is shown only in this response (DEV-05).</summary>
public sealed record NewDeviceInfo(DeviceInfo Device, string ApiKey);
