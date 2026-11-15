namespace AgFieldHub.Core.Domain;

/// <summary>What a device last knew of a field (CON-01; architecture, section 3.2).</summary>
public sealed class DeviceBase
{
    public required Guid DeviceId { get; init; }

    public required Guid FieldId { get; init; }

    /// <summary>The last version the device received or uploaded, or null if it knows none.</summary>
    public Guid? BaseVersionId { get; set; }

    /// <summary>
    /// Parts for which the device holds an older value than the base version, each with the version it knew it from, or null if
    /// it knew no value. This happens when an upload kept another device's change of a part (CON-02).
    /// </summary>
    public IReadOnlyDictionary<string, Guid?> OlderParts { get; set; } = new Dictionary<string, Guid?>();

    /// <summary>The version of the last read that has not yet counted as a download (CON-01).</summary>
    public Guid? UnconfirmedReadVersionId { get; set; }

    public DateTimeOffset? UnconfirmedReadAt { get; set; }
}
