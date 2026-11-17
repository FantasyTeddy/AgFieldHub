namespace AgFieldHub.Core.Domain;

/// <summary>A login session of the web interface, kept on the server so that it can be ended (ADR-0018).</summary>
public sealed class Session
{
    public required Guid Id { get; init; }

    public required Guid UserId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the session ends unless it is used again.</summary>
    public required DateTimeOffset ExpiresAt { get; set; }

    /// <summary>The serialised login of the web framework. Opaque to the core.</summary>
    public required byte[] Ticket { get; set; }
}
