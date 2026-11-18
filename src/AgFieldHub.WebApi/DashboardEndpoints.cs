using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The dashboard (UI-02): what needs attention, recent activity, the devices and the number of fields.</summary>
internal static class DashboardEndpoints
{
    /// <summary>How many activity entries the dashboard shows.</summary>
    private const int RecentActivity = 15;

    public static void MapDashboardEndpoints(this RouteGroupBuilder api)
    {
        // Polled by the web interface (ADR-0017).
        api.MapGet("/dashboard", async Task<Ok<DashboardInfo>> (HttpContext context, FieldViews views, DeviceOperations devices) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var cancellation = context.RequestAborted;
            var allDevices = await devices.ListAsync(userId, cancellation);
            var deviceNames = allDevices.ToDictionary(device => device.Id, device => device.Name);
            var (fieldCount, pairs) = await views.SummarizeAsync(userId, cancellation);
            var duplicates = pairs
                .Select(pair => new DuplicateInfo(pair.First.FieldId, pair.First.Name, pair.Second.FieldId, pair.Second.Name))
                .OrderBy(pair => pair.Name, StringComparer.CurrentCulture)
                .ToArray();

            return TypedResults.Ok(new DashboardInfo(
                fieldCount,
                [.. (await views.ListOpenConflictsAsync(userId, cancellation))
                    .Select(conflict => new OpenConflictInfo(conflict.ConflictId, conflict.FieldId, conflict.FieldName, conflict.CreatedAt))],
                duplicates,
                [.. (await views.CountOpenEntriesAsync(userId, cancellation))
                    .Select(count => new OpenEntriesInfo(count.FieldId, count.FieldName, count.Notices, count.AttentionEntries))],
                [.. allDevices
                    .Where(device => device.RevokedAt is null)
                    .OrderBy(device => device.Name, StringComparer.CurrentCulture)
                    .Select(device => new DashboardDeviceInfo(device.Id, device.Name, device.LastSeenAt))],
                [.. (await views.ListRecentActivityAsync(userId, RecentActivity, cancellation))
                    .Select(entry => new ActivityInfo(
                        entry.Activity.Time,
                        entry.Activity.Kind,
                        entry.Activity.FieldId,
                        entry.FieldName,
                        entry.Activity.DeviceId,
                        FieldDetailInfo.DeviceName(entry.Activity.DeviceId, deviceNames),
                        entry.VersionNumber))]));
        }).WithTags("Dashboard");

        // Two fields are not the same field (VER-07): no longer shown as possible duplicates until either changes.
        api.MapPost("/fields/{id:guid}/duplicates/{otherId:guid}/dismiss", async Task<Results<NoContent, NotFound>> (
            Guid id, Guid otherId, HttpContext context, FieldUserOperations operations) =>
            await operations.DismissDuplicateAsync(WebApiUser.GetUserId(context), id, otherId, context.RequestAborted)
                ? TypedResults.NoContent()
                : TypedResults.NotFound())
            .WithTags("Fields");
    }
}

/// <summary>
/// The dashboard (UI-02). A new account has no devices and no fields; the web interface then shows the device set-up and the
/// guide for moving from AgShare.
/// </summary>
public sealed record DashboardInfo(
    int FieldCount,
    OpenConflictInfo[] Conflicts,
    DuplicateInfo[] PossibleDuplicates,
    OpenEntriesInfo[] OpenEntries,
    DashboardDeviceInfo[] Devices,
    ActivityInfo[] Activity);

/// <summary>Two fields that may be the same (VER-07).</summary>
public sealed record DuplicateInfo(Guid FieldId, string Name, Guid OtherFieldId, string OtherName);

/// <summary>How many notices and attention entries of a field are open (CON-06).</summary>
public sealed record OpenEntriesInfo(Guid FieldId, string FieldName, int Notices, int AttentionEntries);

/// <summary>A device that is not revoked, with when it was last seen (null if never).</summary>
public sealed record DashboardDeviceInfo(Guid Id, string Name, DateTimeOffset? LastSeenAt);

/// <summary>
/// An activity entry: what happened to which field, by which device (<c>DeviceId</c> null: the user in the web interface),
/// and the version it created, if any.
/// </summary>
public sealed record ActivityInfo(
    DateTimeOffset Time,
    ActivityKind Kind,
    Guid FieldId,
    string FieldName,
    Guid? DeviceId,
    string? DeviceName,
    int? VersionNumber);
