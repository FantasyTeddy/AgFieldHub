namespace AgFieldHub.Core.Domain;

/// <summary>
/// A write request as it was received (VER-08, ADR-0031), also when it changed nothing. Notices and attention entries are
/// recorded on it, once per request (CON-06).
/// </summary>
public sealed class Receipt
{
    public required Guid Id { get; init; }

    public required Guid FieldId { get; init; }

    public required Guid DeviceId { get; init; }

    public required DateTimeOffset ReceivedAt { get; init; }

    public required ReceiptKind Kind { get; init; }

    /// <summary>The hash of the original, if the request had a body.</summary>
    public string? OriginalHash { get; init; }

    /// <summary>The parameters of a change request without a body (ADR-0028).</summary>
    public RecordedChange? Change { get; init; }

    /// <summary>The version the request created, if any.</summary>
    public Guid? VersionId { get; init; }

    /// <summary>
    /// The version that was current after the request: the one it created, or the one that stayed current. Notices and
    /// attention entries refer to it.
    /// </summary>
    public Guid? CurrentVersionId { get; init; }

    /// <summary>Parts whose change replaced another device's change that the device may have known.</summary>
    public IReadOnlyList<string> NoticeParts { get; init; } = [];

    /// <summary>Parts whose received value was not applied, because the device may have changed them back.</summary>
    public IReadOnlyList<string> AttentionParts { get; init; } = [];

    /// <summary>Parts of the notice that a later version changed again; they are no longer restored.</summary>
    public IReadOnlyList<string> NoticeOutdatedParts { get; set; } = [];

    /// <summary>Parts of the attention entry that a later version changed again; they are no longer applied.</summary>
    public IReadOnlyList<string> AttentionOutdatedParts { get; set; } = [];

    /// <summary>How the user handled the notice, or null while it is open (CON-06).</summary>
    public EntryHandling? NoticeHandling { get; set; }

    /// <summary>How the user handled the attention entry, or null while it is open (CON-06).</summary>
    public EntryHandling? AttentionHandling { get; set; }

    /// <summary>
    /// Whether the notice or the attention entry is still open: stored, so that the open entries are found by an index instead
    /// of reading every receipt. Kept up to date by <see cref="UpdateOpenEntries"/>.
    /// </summary>
    public bool HasOpenEntries { get; private set; }

    /// <summary>Recomputes <see cref="HasOpenEntries"/> after the parts or the handling changed.</summary>
    public void UpdateOpenEntries() =>
        HasOpenEntries = (NoticeParts.Count > 0 && NoticeHandling is null) || (AttentionParts.Count > 0 && AttentionHandling is null);
}

/// <summary>A notice or an attention entry of a receipt (CON-06).</summary>
public enum EntryKind
{
    Notice,
    Attention,
}

/// <summary>What the user did with a notice or an attention entry.</summary>
public enum EntryAction
{
    /// <summary>The notice was confirmed; nothing changed.</summary>
    Confirmed,

    /// <summary>The variant the upload replaced was restored as a new version.</summary>
    VariantRestored,

    /// <summary>The upload's value was applied as a new version.</summary>
    Applied,

    /// <summary>The attention entry was dismissed; nothing changed.</summary>
    Dismissed,

    /// <summary>Later versions changed all parts of the entry again, so it closed by itself (the user's decision).</summary>
    Outdated,

    /// <summary>
    /// For the notice of a field that an upload restored from the trash: the user moved the field to the trash again.
    /// </summary>
    MovedToTrash,
}

/// <summary>
/// The handling of a notice or an attention entry: the action, when and by whom (none if it closed by itself), the parts it
/// covered (those not changed again since), and the version it created, if any.
/// </summary>
public sealed record EntryHandling(
    EntryAction Action, DateTimeOffset At, Guid? UserId, IReadOnlyList<string> Parts, Guid? VersionId);

public enum ReceiptKind
{
    /// <summary>A complete upload.</summary>
    Upload,

    /// <summary>A change-only request.</summary>
    Change,

    /// <summary>A request to delete the field, which moves it to the trash.</summary>
    FieldDeletion,
}
