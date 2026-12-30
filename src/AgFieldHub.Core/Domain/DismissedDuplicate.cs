namespace AgFieldHub.Core.Domain;

/// <summary>
/// Two fields of a farm that a member marked as not the same field (VER-07). The pair is no longer shown as possible duplicates while both
/// fields keep the name and boundary they had then, recorded as fingerprints; if either changes, the pair is checked again.
/// </summary>
public sealed class DismissedDuplicate
{
    public required Guid Id { get; init; }

    public required Guid FarmId { get; init; }

    /// <summary>The field with the smaller id of the two.</summary>
    public required Guid FieldId { get; init; }

    /// <summary>The field with the larger id of the two.</summary>
    public required Guid OtherFieldId { get; init; }

    public required string FieldFingerprint { get; init; }

    public required string OtherFingerprint { get; init; }

    public required DateTimeOffset DismissedAt { get; init; }
}
