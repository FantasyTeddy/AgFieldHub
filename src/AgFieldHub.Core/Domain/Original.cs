namespace AgFieldHub.Core.Domain;

/// <summary>
/// Data exactly as it was received (ADR-0005). The content is stored as a file named by its hash;
/// identical content is stored once.
/// </summary>
public sealed class Original
{
    /// <summary>The SHA-256 hash of the content, as lower-case hexadecimal.</summary>
    public required string Hash { get; init; }

    public required long Size { get; init; }

    /// <summary>The format of the content, which selects the format reader.</summary>
    public required string Format { get; init; }
}
