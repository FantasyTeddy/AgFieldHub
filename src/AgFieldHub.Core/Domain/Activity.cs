namespace AgFieldHub.Core.Domain;

/// <summary>An event in the activity log, for display (ADR-0015). It is not used to rebuild states.</summary>
public sealed class Activity
{
    public required Guid Id { get; init; }

    public required Guid FarmId { get; init; }

    /// <summary>
    /// Who did it in the web interface, or null if a device did. The account may have been deleted since.
    /// </summary>
    public Guid? UserId { get; init; }

    public required Guid FieldId { get; init; }

    public required DateTimeOffset Time { get; init; }

    public required ActivityKind Kind { get; init; }

    public Guid? DeviceId { get; init; }

    public Guid? VersionId { get; init; }

    /// <summary>For an import: how many fields it created. The entry refers to the first of them.</summary>
    public int? FieldCount { get; init; }
}

public enum ActivityKind
{
    /// <summary>A device uploaded a change, which created a version.</summary>
    Upload,

    /// <summary>A device, or the user in the web interface, moved the field to the trash (DEL-01).</summary>
    Deletion,

    /// <summary>An upload restored the field from the trash, as a new version (DEL-02).</summary>
    Restoration,

    /// <summary>An upload conflicted with another device's change (CON-04).</summary>
    Conflict,

    /// <summary>The user restored an earlier version in the web interface (VER-06).</summary>
    VersionRestored,

    /// <summary>The user resolved a conflict in the web interface (CON-05).</summary>
    ConflictResolved,

    /// <summary>The user confirmed a notice (CON-06).</summary>
    NoticeConfirmed,

    /// <summary>The user restored the variant an upload with a notice replaced (CON-06).</summary>
    VariantRestored,

    /// <summary>The user applied an attention entry (CON-06).</summary>
    AttentionApplied,

    /// <summary>The user dismissed an attention entry (CON-06).</summary>
    AttentionDismissed,

    /// <summary>The user restored the field from the trash in the web interface (DEL-01).</summary>
    TrashRestored,

    /// <summary>The user imported fields from a file (IO-07). There is one entry for all fields of an import.</summary>
    Import,
}
