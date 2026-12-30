namespace AgFieldHub.Core.Domain;

/// <summary>An installation of a client that uses its own API key (ADR-0008).</summary>
public sealed class Device
{
    /// <summary>The longest device name.</summary>
    public const int MaxNameLength = 100;

    public required Guid Id { get; init; }

    /// <summary>The farm whose fields the device reads and writes (ADR-0038).</summary>
    public required Guid FarmId { get; init; }

    public required string Name { get; set; }

    /// <summary>The SHA-256 hash of the API key (ADR-0018). A new key replaces it (DEV-05).</summary>
    public required string KeyHash { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the key was revoked, or null while it is valid (DEV-01).</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>When the device last made a request with a valid key, or null if it never did (DEV-03).</summary>
    public DateTimeOffset? LastSeenAt { get; set; }
}
