using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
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

            return TypedResults.Ok(new DashboardInfo(
                fieldCount,
                [.. (await views.ListOpenConflictsAsync(userId, cancellation))
                    .Select(conflict => DashboardConflictInfo.From(conflict, deviceNames))],
                DuplicateInfo.ListOf(pairs),
                [.. (await views.CountOpenEntriesAsync(userId, cancellation))
                    .Select(count => new OpenEntriesInfo(count.FieldId, count.FieldName, count.Notices, count.AttentionEntries))],
                [.. allDevices
                    .Where(device => device.RevokedAt is null)
                    .OrderBy(device => device.Name, StringComparer.CurrentCulture)
                    .Select(device => new DashboardDeviceInfo(device.Id, device.Name, device.LastSeenAt))],
                [.. (await views.ListRecentActivityAsync(userId, RecentActivity, cancellation))
                    .Select(entry => ActivityInfo.From(entry, deviceNames))]));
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
    DashboardConflictInfo[] Conflicts,
    DuplicateInfo[] PossibleDuplicates,
    OpenEntriesInfo[] OpenEntries,
    DashboardDeviceInfo[] Devices,
    ActivityInfo[] Activity);

/// <summary>
/// An open conflict with the parts both variants changed and who created them: a device, or the web interface if the device's
/// id is null. A name is null also if the device was removed.
/// </summary>
public sealed record DashboardConflictInfo(
    Guid ConflictId,
    Guid FieldId,
    string FieldName,
    DateTimeOffset CreatedAt,
    ConflictSourceInfo Upload,
    ConflictSourceInfo Other,
    ConflictPartNameInfo[] Parts)
{
    public static DashboardConflictInfo From(OpenConflict conflict, IReadOnlyDictionary<Guid, string> deviceNames) => new(
        conflict.ConflictId,
        conflict.FieldId,
        conflict.FieldName,
        conflict.CreatedAt,
        new(conflict.UploadDeviceId, FieldDetailInfo.DeviceName(conflict.UploadDeviceId, deviceNames)),
        new(conflict.OtherDeviceId, FieldDetailInfo.DeviceName(conflict.OtherDeviceId, deviceNames)),
        [.. conflict.Parts.Select(part =>
        {
            var info = PartDifferenceInfo.From(new PartDifference(part, DifferenceKind.Changed));
            return new ConflictPartNameInfo(info.Part, info.LineName);
        })]);
}

/// <summary>Who created a variant of a conflict.</summary>
public sealed record ConflictSourceInfo(Guid? DeviceId, string? DeviceName);

/// <summary>A conflicting part: which one, and for a guidance line its name.</summary>
public sealed record ConflictPartNameInfo(PartKind Part, string? LineName);

/// <summary>Two fields that may be the same (VER-07). Neither is the main one: they are in the order of their names.</summary>
public sealed record DuplicateInfo(Guid FieldId, string Name, Guid OtherFieldId, string OtherName)
{
    internal static DuplicateInfo[] ListOf(IEnumerable<(FieldStamp First, FieldStamp Second)> pairs) =>
    [
        .. pairs
            .Select(pair => StringComparer.CurrentCulture.Compare(pair.First.Name, pair.Second.Name) <= 0 ? pair : (First: pair.Second, Second: pair.First))
            .Select(pair => new DuplicateInfo(pair.First.FieldId, pair.First.Name, pair.Second.FieldId, pair.Second.Name))
            .OrderBy(pair => pair.Name, StringComparer.CurrentCulture),
    ];
}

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
    int? VersionNumber)
{
    public static ActivityInfo From(ActivityEntry entry, IReadOnlyDictionary<Guid, string> deviceNames) => new(
        entry.Activity.Time,
        entry.Activity.Kind,
        entry.Activity.FieldId,
        entry.FieldName,
        entry.Activity.DeviceId,
        FieldDetailInfo.DeviceName(entry.Activity.DeviceId, deviceNames),
        entry.VersionNumber);
}
