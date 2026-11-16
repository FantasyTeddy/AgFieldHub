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

    /// <summary>Parts whose change replaced another device's change that the device may have known.</summary>
    public IReadOnlyList<string> NoticeParts { get; init; } = [];

    /// <summary>Parts whose received value was not applied, because the device may have changed them back.</summary>
    public IReadOnlyList<string> AttentionParts { get; init; } = [];
}

public enum ReceiptKind
{
    /// <summary>A complete upload.</summary>
    Upload,

    /// <summary>A change-only request.</summary>
    Change,

    /// <summary>A request to delete the field, which moves it to the trash.</summary>
    FieldDeletion,
}
