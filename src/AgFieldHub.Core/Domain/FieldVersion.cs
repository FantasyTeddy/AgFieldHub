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
}
