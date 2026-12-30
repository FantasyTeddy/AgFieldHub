namespace AgFieldHub.Core.Domain;

/// <summary>A field of a farm. Its content is held by its versions.</summary>
public sealed class Field
{
    public required Guid Id { get; init; }

    public required Guid FarmId { get; init; }

    /// <summary>The id the client uses for the field, scoped to the farm (ADR-0008, ADR-0038).</summary>
    public required Guid ExternalId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The public flag sent by clients, stored and returned unchanged (ADR-0008).</summary>
    public bool IsPublic { get; set; }

    public Guid CurrentVersionId { get; set; }

    /// <summary>The name of the current version, copied for lists.</summary>
    public required string Name { get; set; }

    /// <summary>The origin of the current version, copied for lists.</summary>
    public required GeoPoint Origin { get; set; }

    /// <summary>When the field was moved to the trash, or null if it is not in the trash (ADR-0008).</summary>
    public DateTimeOffset? TrashedAt { get; set; }

    /// <summary>The device that moved the field to the trash, or null if the user did so in the web interface.</summary>
    public Guid? TrashedByDeviceId { get; set; }

    /// <summary>Makes a version the current one, with the values that are copied from it for lists.</summary>
    public void SetCurrent(FieldVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        CurrentVersionId = version.Id;
        Name = version.State.Name;
        Origin = version.State.Origin;
    }
}
