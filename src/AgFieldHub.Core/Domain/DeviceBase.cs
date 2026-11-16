namespace AgFieldHub.Core.Domain;

/// <summary>
/// What a device may know of a field (CON-01, ADR-0031; architecture, section 3.2): what it sent with its last upload, and the
/// versions it read since. Together these are the device's possible bases.
/// </summary>
public sealed class DeviceBase
{
    public required Guid DeviceId { get; init; }

    public required Guid FieldId { get; init; }

    /// <summary>
    /// What the device holds according to its uploads: after a complete upload, the uploaded state; after a change-only request,
    /// each possible base it had before, with the change applied. Empty if the device never uploaded the field.
    /// </summary>
    public IReadOnlyList<FieldState> SentStates { get; set; } = [];

    /// <summary>The versions the device read since its last upload, with how often each was read.</summary>
    public IReadOnlyDictionary<Guid, int> ReadVersions { get; set; } = new Dictionary<Guid, int>();
}
