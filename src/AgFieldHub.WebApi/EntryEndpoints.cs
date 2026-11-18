using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>Notices and attention entries of a field, and their handling (CON-06).</summary>
internal static class EntryEndpoints
{
    public static void MapEntryEndpoints(this RouteGroupBuilder api)
    {
        var fields = api.MapGroup("/fields").WithTags("Notices and attention entries");

        fields.MapGet("{id:guid}/entries", async Task<Results<Ok<FieldEntriesInfo>, NotFound>> (
            Guid id, HttpContext context, FieldViews views, DeviceOperations devices) =>
        {
            var userId = WebApiUser.GetUserId(context);
            if (await views.GetEntriesAsync(userId, id, context.RequestAborted) is not { } result)
            {
                return TypedResults.NotFound();
            }

            var deviceNames = (await devices.ListAsync(userId, context.RequestAborted)).ToDictionary(device => device.Id, device => device.Name);
            return TypedResults.Ok(new FieldEntriesInfo(
                result.CurrentVersionId, [.. result.Entries.Select(entry => EntryInfo.From(entry, deviceNames))]));
        });

        fields.MapGet("{id:guid}/entries/{receiptId:guid}/{kind}/state", async Task<Results<Ok<FieldStateInfo>, NotFound>> (
            Guid id, Guid receiptId, EntryKind kind, HttpContext context, FieldViews views) =>
            await views.GetEntryStateAsync(WebApiUser.GetUserId(context), id, receiptId, kind, context.RequestAborted) is { } state
                ? TypedResults.Ok(FieldStateInfo.From(state))
                : TypedResults.NotFound());

        fields.MapPost("{id:guid}/entries/{receiptId:guid}/{kind}/handle", async Task<Results<Ok<ResolvedInfo>, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, Guid receiptId, EntryKind kind, HandleEntryRequest request, HttpContext context, FieldUserOperations operations) =>
        {
            if (!Enum.IsDefined(request.Action))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var result = await operations.HandleEntryAsync(
                WebApiUser.GetUserId(context), id, receiptId, kind, request.Action, request.CurrentVersionId, context.RequestAborted);
            return result.Outcome switch
            {
                EntryOutcome.Handled => TypedResults.Ok(new ResolvedInfo(result.Version?.Id, result.Version?.Number)),
                EntryOutcome.AlreadyHandled => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.AlreadyHandled),
                EntryOutcome.FieldChanged => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FieldChanged),
                EntryOutcome.FieldInTrash => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FieldInTrash),
                EntryOutcome.InvalidAction => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest),
                _ => TypedResults.NotFound(),
            };
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        fields.MapPost("{id:guid}/entries/confirm-all", async Task<Results<Ok<ConfirmedAllInfo>, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, ConfirmAllRequest request, HttpContext context, FieldUserOperations operations) =>
        {
            var entries = (request.Entries ?? []).Select(entry => (entry.ReceiptId, entry.Kind)).ToList();
            if (entries.Count == 0 || entries.Any(entry => !Enum.IsDefined(entry.Kind)))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            return await operations.ConfirmAllAsync(WebApiUser.GetUserId(context), id, entries, context.RequestAborted) is { } handled
                ? TypedResults.Ok(new ConfirmedAllInfo(handled))
                : TypedResults.NotFound();
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }
}

/// <summary>The open notices and attention entries of a field, newest first, and the current version they refer to.</summary>
public sealed record FieldEntriesInfo(Guid CurrentVersionId, EntryInfo[] Entries);

/// <summary>
/// A part of an entry. <c>Outdated</c> if a later version changed it again; such parts are not restored or applied.
/// <c>Change</c> is what the upload did to the part: for a notice compared with the replaced variant, for an attention entry
/// compared with the value that stayed.
/// </summary>
public sealed record EntryPartInfo(PartKind Part, string? LineName, bool Outdated, DifferenceKind? Change);

/// <summary>
/// An open notice or attention entry (CON-06). <c>VersionNumber</c> is the version the upload left current;
/// <c>OtherVersionNumber</c>, for a notice, the version whose value it replaced.
/// </summary>
public sealed record EntryInfo(
    Guid ReceiptId,
    EntryKind Kind,
    DateTimeOffset ReceivedAt,
    Guid DeviceId,
    string? DeviceName,
    EntryPartInfo[] Parts,
    int VersionNumber,
    Guid? OtherVersionId,
    int? OtherVersionNumber,
    bool CanRestoreVariant,
    bool CanApply,
    bool LinesAdded,
    bool CanMoveToTrash)
{
    public static EntryInfo From(FieldEntry entry, IReadOnlyDictionary<Guid, string> deviceNames) => new(
        entry.Receipt.Id,
        entry.Kind,
        entry.Receipt.ReceivedAt,
        entry.Receipt.DeviceId,
        deviceNames.GetValueOrDefault(entry.Receipt.DeviceId),
        [.. entry.Parts.Select(part =>
        {
            if (part.Part == FieldParts.Field)
            {
                return new EntryPartInfo(PartKind.Field, null, part.Outdated, null);
            }

            var info = PartDifferenceInfo.From(new PartDifference(part.Part, DifferenceKind.Changed));
            return new EntryPartInfo(info.Part, info.LineName, part.Outdated, part.Change);
        })],
        entry.Reference.Number,
        entry.OtherVersionId,
        // The replaced variant is the predecessor of the version the upload created.
        entry.OtherVersionId is null ? null : entry.Reference.Number - 1,
        entry.CanRestoreVariant,
        entry.CanApply,
        entry.LinesAdded,
        entry.CanMoveToTrash);
}

/// <summary>
/// The action for an entry: <c>Confirmed</c> or <c>VariantRestored</c> for a notice, <c>Dismissed</c> or <c>Applied</c> for an
/// attention entry, and the current version the user saw.
/// </summary>
public sealed record HandleEntryRequest(EntryAction Action, Guid CurrentVersionId);

/// <summary>An entry the user saw.</summary>
public sealed record EntryReference(Guid ReceiptId, EntryKind Kind);

/// <summary>The entries "Confirm all" confirms or dismisses: the ones the user saw.</summary>
public sealed record ConfirmAllRequest(EntryReference[]? Entries);

/// <summary>How many entries were handled; entries handled meanwhile are left out.</summary>
public sealed record ConfirmedAllInfo(int Handled);
