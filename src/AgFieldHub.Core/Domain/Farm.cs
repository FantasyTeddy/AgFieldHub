namespace AgFieldHub.Core.Domain;

/// <summary>A farm: its members work together with its fields and devices (FRM-01, ADR-0038).</summary>
public sealed class Farm
{
    /// <summary>How many farms a user can own and still create another one (FRM-01). The bell asks for all of them every few seconds.</summary>
    public const int MaximumOwned = 50;

    public required Guid Id { get; init; }

    /// <summary>The name an owner gave the farm, or null while it has none. It is then shown as "My farm".</summary>
    public string? Name { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// When the farm is deleted for good, or null. Until then it is locked: nobody can open its fields and devices, and its devices
    /// are refused (FRM-08).
    /// </summary>
    public DateTimeOffset? DeletionDueAt { get; set; }

    /// <summary>The owner who deleted the farm. Null while it is not to be deleted, and once that account is deleted.</summary>
    public Guid? DeletedBy { get; set; }

    /// <summary>The farm is deleted together with the account of <see cref="DeletedBy"/>; cancelling that also keeps the farm (FRM-05).</summary>
    public bool DeletedWithAccount { get; set; }

    /// <summary>The name of a farm as it is stored, or null if it is not accepted: the same rules as for the name of a person.</summary>
    public static string? NormaliseName(string? name) => Account.NormaliseName(name);

    /// <summary>A new farm of the user, who is its owner.</summary>
    public static (Farm Farm, FarmMember Owner) CreateFor(Guid userId, DateTimeOffset now, string? name = null)
    {
        var farm = new Farm { Id = Guid.CreateVersion7(now), Name = name, CreatedAt = now };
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
/// <remarks><c>Locked</c>: the farm is to be deleted, so nothing in it can be opened or changed (FRM-08).</remarks>
public sealed record FarmAccess(Guid FarmId, Guid UserId, FarmRole Role, bool Locked = false);
