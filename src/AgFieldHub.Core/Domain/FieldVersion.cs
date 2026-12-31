namespace AgFieldHub.Core.Domain;

/// <summary>An immutable version of a field (ADR-0008, ADR-0015).</summary>
public sealed class FieldVersion
{
    public required Guid Id { get; init; }

    public required Guid FieldId { get; init; }

    /// <summary>The number of the version within its field (1, 2, 3, ...), for display only.</summary>
    public required int Number { get; init; }

    public Guid? PredecessorId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The device that sent the data, if the version was created by a client.</summary>
    public Guid? DeviceId { get; init; }

    /// <summary>The connector through which the data was received, for example "agshare".</summary>
    public required string Connector { get; init; }

    public required VersionKind Kind { get; init; }

    /// <summary>The hash of the original data, if the version has an original.</summary>
    public string? OriginalHash { get; init; }

    /// <summary>
    /// The combination record (ADR-0016): the parts taken from the received data. All other parts are taken from the
    /// predecessor. Null if the version takes everything from the received data, as the first version of a field does.
    /// </summary>
    public IReadOnlyList<string>? TakenParts { get; init; }

    /// <summary>The parameters of a change request without a body, which has no original (ADR-0028).</summary>
    public RecordedChange? Change { get; init; }

    /// <summary>
    /// True if the version's guidance line was added to the lines of its name instead of replacing a single line, because the
    /// device sent a line of that name directly before (ADR-0033).
    /// </summary>
    public bool AddsGuidanceLine { get; init; }

    /// <summary>The user who created the version in the web interface, for example by restoring a version.</summary>
    public Guid? UserId { get; init; }

    /// <summary>For a restore: the version whose state this version takes (VER-06).</summary>
    public Guid? RestoredVersionId { get; init; }

    /// <summary>For a resolution: the conflict it resolves (CON-05).</summary>
    public Guid? ResolvedConflictId { get; init; }

    /// <summary>
    /// For a resolution or a restored variant: for each part, in order, the version whose value of the part the version takes.
    /// All other parts are taken from the predecessor (architecture, sections 3.4 and 3.5).
    /// </summary>
    public IReadOnlyList<ResolutionChoice>? ResolutionChoices { get; init; }

    /// <summary>For an import: what of the original the field was made from (ADR-0039).</summary>
    public ImportSource? Import { get; init; }

    public required FieldState State { get; init; }
}

public enum VersionKind
{
    /// <summary>A complete upload from a client.</summary>
    Upload,

    /// <summary>A change-only upload from a client, for example a new boundary or a deleted guidance line.</summary>
    Change,

    /// <summary>The user restored an earlier version; the state is a copy of that version's state (VER-06).</summary>
    Restore,

    /// <summary>The user resolved a conflict; each conflicting part is taken from the chosen version (CON-05).</summary>
    Resolution,

    /// <summary>
    /// The user restored the variant that an upload with a notice replaced: the parts are taken from that variant's version,
    /// recorded like the choices of a resolution (CON-06).
    /// </summary>
    VariantRestored,

    /// <summary>
    /// The user applied an attention entry: the parts are taken from the receipt's original, recorded like an upload's
    /// combination record (CON-06).
    /// </summary>
    AttentionApplied,

    /// <summary>The user imported the field from a file; this is always the first version (IO-07).</summary>
    Import,
}

/// <summary>A part of a field and the version whose value of the part a resolution takes.</summary>
public sealed record ResolutionChoice(string Part, Guid VersionId);
