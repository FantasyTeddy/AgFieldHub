using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The farm's fields: list, map, history and comparison (UI-04, UI-05, VER-07).</summary>
internal static class FieldEndpoints
{
    public static void MapFieldEndpoints(this RouteGroupBuilder api)
    {
        var fields = api.MapGroup("/fields").WithTags("Fields");

        fields.MapGet("", async Task<Ok<FieldListItemInfo[]>> (HttpContext context, FieldViews views) =>
        {
            var list = await views.ListAsync(WebApiFarm.GetId(context), context.RequestAborted);
            return TypedResults.Ok(list.Select(FieldListItemInfo.From).ToArray());
        });

        fields.MapGet("{id:guid}", async Task<Results<Ok<FieldDetailInfo>, NotFound>> (
            Guid id, HttpContext context, FieldViews views, DeviceOperations devices) =>
        {
            var farmId = WebApiFarm.GetId(context);
            var view = await views.GetAsync(farmId, id, context.RequestAborted);
            if (view is null)
            {
                return TypedResults.NotFound();
            }

            var deviceNames = await DeviceNamesAsync(devices, farmId, context.RequestAborted);
            var people = await People.LoadAsync(
                context,
                view.History.SelectMany(group => group.Versions).Select(version => version.UserId)
                    .Concat(view.RestoredFromTrash.Values.Select(deletion => deletion?.UserId))
                    .Append(view.TrashedByUserId));
            return TypedResults.Ok(FieldDetailInfo.From(view, deviceNames, people));
        });

        fields.MapGet("{id:guid}/versions/{versionId:guid}", async Task<Results<Ok<VersionDetailInfo>, NotFound>> (
            Guid id, Guid versionId, HttpContext context, FieldViews views, DeviceOperations devices) =>
        {
            var farmId = WebApiFarm.GetId(context);
            var view = await views.GetVersionAsync(farmId, id, versionId, context.RequestAborted);
            if (view is null)
            {
                return TypedResults.NotFound();
            }

            var deviceNames = await DeviceNamesAsync(devices, farmId, context.RequestAborted);
            return TypedResults.Ok(VersionDetailInfo.From(view, deviceNames));
        });
    }

    /// <summary>Restoring an earlier version as a new version (VER-06).</summary>
    public static void MapFieldActionEndpoints(this RouteGroupBuilder api)
    {
        var fields = api.MapGroup("/fields").WithTags("Fields");

        fields.MapPost("{id:guid}/versions/{versionId:guid}/restore", async Task<Results<Ok<RestoredInfo>, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, Guid versionId, HttpContext context, FieldUserOperations operations) =>
        {
            var result = await operations.RestoreAsync(WebApiFarm.GetAccess(context), id, versionId, context.RequestAborted);
            return result.Outcome switch
            {
                RestoreOutcome.Restored => TypedResults.Ok(new RestoredInfo(result.Version!.Id, result.Version.Number)),
                RestoreOutcome.AlreadyCurrent => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.AlreadyCurrent),
                RestoreOutcome.FieldInTrash => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FieldInTrash),
                _ => TypedResults.NotFound(),
            };
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);
    }

    private static async Task<IReadOnlyDictionary<Guid, string>> DeviceNamesAsync(
        DeviceOperations devices, Guid farmId, CancellationToken cancellationToken) =>
        (await devices.ListAsync(farmId, cancellationToken)).ToDictionary(device => device.Id, device => device.Name);
}

/// <summary>A position in WGS84 degrees.</summary>
public sealed record PointInfo(double Lat, double Lon)
{
    public static PointInfo From(GeoPoint point) => new(point.Latitude, point.Longitude);

    public static PointInfo[] From(IEnumerable<GeoPoint> points) => [.. points.Select(From)];
}

public sealed record BoundaryInfo(PointInfo[] Outer, PointInfo[][] Holes)
{
    public static BoundaryInfo? From(Boundary? boundary) =>
        boundary is null ? null : new(PointInfo.From(boundary.Outer), [.. boundary.Holes.Select(PointInfo.From)]);
}

public sealed record GuidanceLineInfo(string Name, GuidanceLineType Type, PointInfo[] Points);

/// <summary>The content of a field after a version.</summary>
public sealed record FieldStateInfo(string Name, PointInfo Origin, BoundaryInfo? Boundary, GuidanceLineInfo[] GuidanceLines)
{
    public static FieldStateInfo From(FieldState state) => new(
        state.Name,
        PointInfo.From(state.Origin),
        BoundaryInfo.From(state.Boundary),
        [.. state.GuidanceLines.Select(line => new GuidanceLineInfo(line.Name, line.Type, PointInfo.From(line.Points)))]);
}

/// <summary>A part of a field: the name, the origin, the boundary, or the guidance lines of a name (CON-02).</summary>
public enum PartKind
{
    Name,
    Origin,
    Boundary,
    GuidanceLine,

    /// <summary>The field as a whole, for a notice that an upload restored it from the trash (DEL-02).</summary>
    Field,
}

/// <summary>A part that differs between two versions. <c>LineName</c> is set for guidance lines.</summary>
public sealed record PartDifferenceInfo(PartKind Part, string? LineName, DifferenceKind Change)
{
    private const string LinePrefix = "line:";

    public static PartDifferenceInfo From(PartDifference difference) => difference.Part switch
    {
        FieldParts.Name => new(PartKind.Name, null, difference.Kind),
        FieldParts.Origin => new(PartKind.Origin, null, difference.Kind),
        FieldParts.Boundary => new(PartKind.Boundary, null, difference.Kind),
        var part when part.StartsWith(LinePrefix, StringComparison.Ordinal) =>
            new(PartKind.GuidanceLine, part[LinePrefix.Length..], difference.Kind),
        var part => throw new InvalidOperationException($"Unknown part {part}."),
    };

    public static PartDifferenceInfo[] From(IEnumerable<PartDifference> differences) => [.. differences.Select(From)];
}

/// <summary>A field in the list. <c>OpenEntries</c> counts its open notices and attention entries (CON-06).</summary>
public sealed record FieldListItemInfo(
    Guid Id,
    string Name,
    BoundaryInfo? Boundary,
    double Area,
    DateTimeOffset LastChangedAt,
    int OpenConflicts,
    Guid[] PossibleDuplicates,
    int OpenEntries)
{
    public static FieldListItemInfo From(FieldListItem item) => new(
        item.Id,
        item.Name,
        BoundaryInfo.From(item.Boundary),
        item.Area,
        item.LastChangedAt,
        item.OpenConflicts,
        [.. item.PossibleDuplicates],
        item.OpenEntries);
}

/// <summary>
/// A version in the history, by a device or by <c>Person</c> in the web interface, with what it changed compared with its predecessor. <c>RestoredVersionNumber</c> is set for a
/// restore; <c>RestoredFromTrash</c> for an upload that restored the field from the trash (DEL-02);
/// <c>ImportedFrom</c> for an import (IO-07).
/// </summary>
public sealed record VersionInfo(
    Guid Id,
    int Number,
    DateTimeOffset CreatedAt,
    Guid? DeviceId,
    string? DeviceName,
    PersonInfo? Person,
    VersionKind Kind,
    int? RestoredVersionNumber,
    PartDifferenceInfo[] Changes,
    TrashDeletionInfo? RestoredFromTrash,
    ImportedFromInfo? ImportedFrom);

/// <summary>The file an imported field came from, and its format, for example "shapefile".</summary>
public sealed record ImportedFromInfo(string FileName, string Format);

/// <summary>
/// Who moved a field to the trash, and when: a device, or <c>Person</c> in the web interface. <c>DeviceName</c> is
/// null also if the device was removed. All fields are null if the deletion is not known.
/// </summary>
public sealed record TrashDeletionInfo(DateTimeOffset? DeletedAt, Guid? DeviceId, string? DeviceName, PersonInfo? Person);

/// <summary>The version that a restore created.</summary>
public sealed record RestoredInfo(Guid VersionId, int Number);

/// <summary>Consecutive versions from the same device, shown as one upload (UI-05). Newest first.</summary>
public sealed record UploadGroupInfo(Guid? DeviceId, string? DeviceName, VersionInfo[] Versions);

public sealed record FieldDetailInfo(
    Guid Id,
    FieldStateInfo State,
    double Area,
    Guid CurrentVersionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? TrashedAt,
    Guid? TrashedByDeviceId,
    string? TrashedByDeviceName,
    PersonInfo? TrashedBy,
    int OpenConflicts,
    UploadGroupInfo[] History)
{
    internal static FieldDetailInfo From(FieldView view, IReadOnlyDictionary<Guid, string> deviceNames, People people)
    {
        var numbers = view.History.SelectMany(group => group.Versions).ToDictionary(version => version.Id, version => version.Number);
        return From(view, deviceNames, people, numbers);
    }

    private static FieldDetailInfo From(
        FieldView view, IReadOnlyDictionary<Guid, string> deviceNames, People people, IReadOnlyDictionary<Guid, int> numbers) => new(
        view.Field.Id,
        FieldStateInfo.From(view.Current.State),
        view.Area,
        view.Current.Id,
        view.Field.CreatedAt,
        view.Field.TrashedAt,
        view.Field.TrashedByDeviceId,
        DeviceName(view.Field.TrashedByDeviceId, deviceNames),
        people.Find(view.TrashedByUserId),
        view.OpenConflicts,
        [.. view.History.Select(group => new UploadGroupInfo(
            group.DeviceId,
            DeviceName(group.DeviceId, deviceNames),
            [.. group.Versions.Select(version => new VersionInfo(
                version.Id,
                version.Number,
                version.CreatedAt,
                version.DeviceId,
                DeviceName(version.DeviceId, deviceNames),
                people.Find(version.UserId),
                version.Kind,
                version.RestoredVersionId is { } restored ? numbers.GetValueOrDefault(restored) : null,
                PartDifferenceInfo.From(view.Changes[version.Id]),
                view.RestoredFromTrash.TryGetValue(version.Id, out var deletion)
                    ? new TrashDeletionInfo(deletion?.Time, deletion?.DeviceId, DeviceName(deletion?.DeviceId, deviceNames), people.Find(deletion?.UserId))
                    : null,
                version.Import is { } import && view.ImportFormat is { } format ? new ImportedFromInfo(import.FileName, format) : null))]))]);

    internal static string? DeviceName(Guid? deviceId, IReadOnlyDictionary<Guid, string> deviceNames) =>
        deviceId is { } id ? deviceNames.GetValueOrDefault(id) : null;
}

/// <summary>A version with its content and how the current version differs from it.</summary>
public sealed record VersionDetailInfo(
    Guid Id,
    int Number,
    DateTimeOffset CreatedAt,
    string? DeviceName,
    bool IsCurrent,
    double Area,
    FieldStateInfo State,
    PartDifferenceInfo[] DifferencesToCurrent)
{
    public static VersionDetailInfo From(VersionView view, IReadOnlyDictionary<Guid, string> deviceNames) => new(
        view.Version.Id,
        view.Version.Number,
        view.Version.CreatedAt,
        FieldDetailInfo.DeviceName(view.Version.DeviceId, deviceNames),
        view.Version.Id == view.Current.Id,
        view.Area,
        FieldStateInfo.From(view.Version.State),
        PartDifferenceInfo.From(view.Differences));
}
