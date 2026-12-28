using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>Open conflicts and their resolution (CON-04, CON-05, UI-03).</summary>
internal static class ConflictEndpoints
{
    public static void MapConflictEndpoints(this RouteGroupBuilder api)
    {
        // For the count in the navigation of every page; polled by the web interface (ADR-0017).
        api.MapGet("/conflicts", async Task<Ok<OpenConflictInfo[]>> (HttpContext context, FieldViews views) =>
        {
            var conflicts = await views.ListOpenConflictsAsync(WebApiUser.GetUserId(context), context.RequestAborted);
            return TypedResults.Ok(conflicts
                .Select(conflict => new OpenConflictInfo(conflict.ConflictId, conflict.FieldId, conflict.FieldName, conflict.CreatedAt))
                .ToArray());
        }).WithTags("Conflicts");

        var fields = api.MapGroup("/fields").WithTags("Conflicts");

        fields.MapGet("{id:guid}/conflicts", async Task<Results<Ok<FieldConflictInfo[]>, NotFound>> (
            Guid id, HttpContext context, FieldViews views, DeviceOperations devices) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var conflicts = await views.GetConflictsAsync(userId, id, context.RequestAborted);
            if (conflicts is null)
            {
                return TypedResults.NotFound();
            }

            var deviceNames = (await devices.ListAsync(userId, context.RequestAborted)).ToDictionary(device => device.Id, device => device.Name);
            return TypedResults.Ok(conflicts.Select(conflict => FieldConflictInfo.From(conflict, deviceNames)).ToArray());
        });

        fields.MapPost("{id:guid}/conflicts/{conflictId:guid}/resolve", async Task<Results<Ok<ResolvedInfo>, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, Guid conflictId, ResolveRequest request, HttpContext context, FieldUserOperations operations) =>
        {
            var choices = new Dictionary<string, ConflictChoice>(StringComparer.Ordinal);
            foreach (var choice in request.Choices ?? [])
            {
                if (Parts.Key(choice.Part, choice.LineName) is not { } key || !Enum.IsDefined(choice.Choice) || !choices.TryAdd(key, choice.Choice))
                {
                    return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
                }
            }

            var result = await operations.ResolveConflictAsync(
                WebApiUser.GetUserId(context), id, conflictId, request.CurrentVersionId, choices, context.RequestAborted);
            return result.Outcome switch
            {
                ResolveOutcome.Resolved => TypedResults.Ok(new ResolvedInfo(result.Version!.Id, result.Version.Number)),
                ResolveOutcome.ClosedWithoutChange => TypedResults.Ok(new ResolvedInfo(null, null)),
                ResolveOutcome.FieldChanged => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FieldChanged),
                ResolveOutcome.AlreadyResolved => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.AlreadyResolved),
                ResolveOutcome.FieldInTrash => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FieldInTrash),
                ResolveOutcome.InvalidChoices => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest),
                _ => TypedResults.NotFound(),
            };
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);
    }
}

/// <summary>Converts between the parts of the web API and the part keys of the core.</summary>
internal static class Parts
{
    public static string? Key(PartKind part, string? lineName) => part switch
    {
        PartKind.Name => FieldParts.Name,
        PartKind.Origin => FieldParts.Origin,
        PartKind.Boundary => FieldParts.Boundary,
        // A line can have an empty name; such a line is a part like any other.
        PartKind.GuidanceLine when lineName is not null => FieldParts.GuidanceLine(lineName),
        _ => null,
    };
}

/// <summary>An open conflict, for the count of the bell on every page (UI-03).</summary>
public sealed record OpenConflictInfo(Guid ConflictId, Guid FieldId, string FieldName, DateTimeOffset CreatedAt);

/// <summary>A variant of a conflict: the version, its area (0 without a boundary) and its content.</summary>
/// <remarks><c>DeviceId</c> is null for a version created in the web interface; <c>DeviceName</c> is null if the device was removed.</remarks>
public sealed record ConflictVariantInfo(
    Guid VersionId, int Number, DateTimeOffset CreatedAt, Guid? DeviceId, string? DeviceName, double Area, FieldStateInfo State);

/// <summary>
/// A conflicting part, and the variant whose value is in use now: <c>Current</c> if a later version changed the part again.
/// </summary>
public sealed record ConflictPartInfo(PartKind Part, string? LineName, ConflictChoice InUse);

/// <summary>
/// An open conflict of a field (CON-04): the conflicting upload, which became current then, and the other variant, which was
/// current before. <c>CurrentVersionId</c> is the current version that <c>InUse</c> refers to; a resolution sends it back.
/// </summary>
public sealed record FieldConflictInfo(
    Guid Id,
    DateTimeOffset CreatedAt,
    Guid CurrentVersionId,
    ConflictVariantInfo Upload,
    ConflictVariantInfo Other,
    ConflictPartInfo[] Parts)
{
    public static FieldConflictInfo From(ConflictView view, IReadOnlyDictionary<Guid, string> deviceNames) => new(
        view.Conflict.Id,
        view.Conflict.CreatedAt,
        view.CurrentVersionId,
        Variant(view.Upload, deviceNames),
        Variant(view.Other, deviceNames),
        [.. view.Parts.Select(part =>
        {
            var info = PartDifferenceInfo.From(new PartDifference(part.Part, DifferenceKind.Changed));
            return new ConflictPartInfo(info.Part, info.LineName, part.InUse);
        })]);

    private static ConflictVariantInfo Variant(Core.Domain.FieldVersion version, IReadOnlyDictionary<Guid, string> deviceNames) =>
        new(version.Id, version.Number, version.CreatedAt, version.DeviceId, FieldDetailInfo.DeviceName(version.DeviceId, deviceNames),
            FieldViews.AreaOf(version.State), FieldStateInfo.From(version.State));
}

/// <summary>The choice for one conflicting part.</summary>
public sealed record ConflictPartChoice(PartKind Part, string? LineName, ConflictChoice Choice);

/// <summary>
/// A resolution: a choice for each conflicting part, and the current version the user saw. If the field changed since, the
/// resolution is refused.
/// </summary>
public sealed record ResolveRequest(Guid CurrentVersionId, ConflictPartChoice[]? Choices);

/// <summary>The version a resolution created, or none if the chosen values were already current.</summary>
public sealed record ResolvedInfo(Guid? VersionId, int? Number);
