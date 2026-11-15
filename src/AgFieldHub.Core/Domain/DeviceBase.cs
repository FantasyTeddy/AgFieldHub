namespace AgFieldHub.Core.Domain;

/// <summary>What a device last knew of a field, from its uploads (CON-01, ADR-0029; architecture, section 3.2).</summary>
public sealed class DeviceBase
{
    public required Guid DeviceId { get; init; }

    public required Guid FieldId { get; init; }

    /// <summary>The version that resulted from the device's last upload, or null if it never uploaded the field.</summary>
    public Guid? BaseVersionId { get; set; }

    /// <summary>
    /// Parts for which the device holds an older value than the base version, each with the version it knew it from, or null if
    /// it knew no value. This happens when an upload kept another device's change of a part (CON-02).
    /// </summary>
    public IReadOnlyDictionary<string, Guid?> OlderParts { get; set; } = new Dictionary<string, Guid?>();
}
