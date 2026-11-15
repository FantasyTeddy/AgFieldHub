namespace AgFieldHub.Core.Domain;

/// <summary>An installation of a client that uses its own API key (ADR-0008).</summary>
public sealed class Device
{
    public required Guid Id { get; init; }

    public required Guid UserId { get; init; }

    public required string Name { get; set; }

    /// <summary>The SHA-256 hash of the API key (ADR-0018).</summary>
    public required string KeyHash { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }
}
