namespace AgFieldHub.Core.Domain;

/// <summary>Parts of a field that two devices changed differently (ADR-0008, CON-04).</summary>
public sealed class Conflict
{
    public required Guid Id { get; init; }

    public required Guid FieldId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The version created by the conflicting upload. It became the current version.</summary>
    public required Guid VersionId { get; init; }

    /// <summary>The other variant: the current version before the upload.</summary>
    public required Guid OtherVersionId { get; init; }

    /// <summary>The version the uploading device last knew, if any.</summary>
    public Guid? BaseVersionId { get; init; }

    /// <summary>The conflicting parts.</summary>
    public required IReadOnlyList<string> Parts { get; init; }

    /// <summary>The version that resolved the conflict, or null while it is open.</summary>
    public Guid? ResolutionVersionId { get; set; }
}
