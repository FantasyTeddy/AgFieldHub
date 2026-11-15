namespace AgFieldHub.Core.Domain;

/// <summary>What a device last knew of a field, from its uploads and downloads (CON-01, ADR-0030; architecture, section 3.2).</summary>
public sealed class DeviceBase
{
    public required Guid DeviceId { get; init; }

    public required Guid FieldId { get; init; }

    /// <summary>The version that resulted from the device's last upload, or that it downloaded; null if neither happened.</summary>
    public Guid? BaseVersionId { get; set; }

    /// <summary>
    /// Parts for which the device holds an older value than the base version, each with the version it knew it from, or null if
    /// it knew no value. This happens when an upload kept another device's change of a part (CON-02).
    /// </summary>
    public IReadOnlyDictionary<string, Guid?> OlderParts { get; set; } = new Dictionary<string, Guid?>();

    /// <summary>
    /// The version of the device's last read of the field that was not (yet) recognised as a download, for example a preview
    /// (ADR-0030).
    /// </summary>
    public Guid? UnconfirmedReadVersionId { get; set; }

    public DateTimeOffset? UnconfirmedReadAt { get; set; }
}
