namespace AgFieldHub.Core.Domain;

/// <summary>A farm: its members work together with its fields and devices (FRM-01, ADR-0038).</summary>
public sealed class Farm
{
    public required Guid Id { get; init; }

    /// <summary>The name an owner gave the farm, or null while it has none. It is then shown as "My farm".</summary>
    public string? Name { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>A new farm of the user, who is its owner.</summary>
    public static (Farm Farm, FarmMember Owner) CreateFor(Guid userId, DateTimeOffset now)
    {
        var farm = new Farm { Id = Guid.CreateVersion7(now), CreatedAt = now };
        return (farm, new FarmMember { FarmId = farm.Id, UserId = userId, Role = FarmRole.Owner, JoinedAt = now });
    }
}

/// <summary>A user who belongs to a farm (FRM-01).</summary>
public sealed class FarmMember
{
    public required Guid FarmId { get; init; }

    public required Guid UserId { get; init; }

    public required FarmRole Role { get; set; }

    public required DateTimeOffset JoinedAt { get; init; }
}

/// <summary>What a member may do in a farm (FRM-02).</summary>
public enum FarmRole
{
    Member,
    Owner,
}

/// <summary>A user who works in a farm they are a member of: whose fields and devices, and who does something with them.</summary>
public sealed record FarmAccess(Guid FarmId, Guid UserId, FarmRole Role);
