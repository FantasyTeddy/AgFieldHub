using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// A part of a notice or an attention entry; <c>Outdated</c> if a later version changed it again. <c>Change</c> says what the
/// upload did to the part: for a notice, compared with the variant it replaced; for an attention entry, compared with the value
/// that stayed. Null if unknown.
/// </summary>
public sealed record EntryPart(string Part, bool Outdated, DifferenceKind? Change = null);

/// <summary>
/// An open notice or attention entry (CON-06), as the user sees it.
/// </summary>
/// <param name="Receipt">The receipt of the upload.</param>
/// <param name="Kind">Whether this is the receipt's notice or its attention entry.</param>
/// <param name="Reference">
/// The version the upload left current: the version it created, or the version that was current if it created none.
/// </param>
/// <param name="OtherVersionId">For a notice: the version whose value the upload replaced, if it can be restored.</param>
/// <param name="Parts">The parts, each marked if a later version changed it again.</param>
public sealed record FieldEntry(Receipt Receipt, EntryKind Kind, FieldVersion Reference, Guid? OtherVersionId, IReadOnlyList<EntryPart> Parts)
{
    /// <summary>The parts not changed again since: the ones a restore or an apply takes.</summary>
    public IReadOnlyList<string> OpenParts => [.. Parts.Where(part => !part.Outdated).Select(part => part.Part)];

    /// <summary>An entry whose parts were all changed again is moot and closes by itself (the user's decision).</summary>
    public bool IsOpen => OpenParts.Count > 0;

    /// <summary>
    /// A notice that guidance lines were added under a name that has other lines (ADR-0032, ADR-0033): nothing was replaced;
    /// the older lines were kept. It can only be confirmed (the user's decision).
    /// </summary>
    public bool LinesAdded => Kind == EntryKind.Notice && Reference.AddsGuidanceLine;

    /// <summary>
    /// For a notice: whether the replaced variant can be restored. A field restored from the trash by an upload, and added
    /// lines, have no variant to restore; they can only be confirmed.
    /// </summary>
    public bool CanRestoreVariant =>
        Kind == EntryKind.Notice && !LinesAdded && OtherVersionId is not null && RestorableParts.Count > 0;

    /// <summary>
    /// For the notice of a field that an upload restored from the trash (DEL-02): whether the user can move it to the trash
    /// again instead of confirming the notice.
    /// </summary>
    public bool CanMoveToTrash => Kind == EntryKind.Notice && Parts.Any(part => part.Part == FieldParts.Field);

    /// <summary>For an attention entry: whether the upload's value can be applied, which needs its original.</summary>
    public bool CanApply => Kind == EntryKind.Attention && Receipt.OriginalHash is not null;

    /// <summary>The open parts a restore takes from the replaced variant.</summary>
    public IReadOnlyList<string> RestorableParts => [.. OpenParts.Where(part => part != FieldParts.Field)];

    /// <summary>
    /// Describes an entry of a receipt, or returns null if the receipt has no such entry or it is closed.
    /// </summary>
    /// <param name="receipt">The receipt.</param>
    /// <param name="kind">Its notice or its attention entry.</param>
    /// <param name="reference">The version that was current after the request (<see cref="Receipt.CurrentVersionId"/>).</param>
    public static FieldEntry? Describe(Receipt receipt, EntryKind kind, FieldVersion reference)
    {
        var (parts, outdated, handling) = kind == EntryKind.Notice
            ? (receipt.NoticeParts, receipt.NoticeOutdatedParts, receipt.NoticeHandling)
            : (receipt.AttentionParts, receipt.AttentionOutdatedParts, receipt.AttentionHandling);
        if (parts.Count == 0 || handling is not null)
        {
            return null;
        }

        // Parts that later versions changed again are marked when those versions are written (OpenEntries).
        var described = parts.Select(part => new EntryPart(part, outdated.Contains(part))).ToList();
        var other = kind == EntryKind.Notice && receipt.VersionId == reference.Id ? reference.PredecessorId : null;
        return new FieldEntry(receipt, kind, reference, other, described);
    }

    /// <summary>Whether two states have the same value of a part, including both lacking it.</summary>
    public static bool SameValue(string part, FieldState first, FieldState second) =>
        PartCombination.Has(first, part) == PartCombination.Has(second, part)
        && (!PartCombination.Has(first, part) || PartCombination.AreEqual(part, first, second));
}
