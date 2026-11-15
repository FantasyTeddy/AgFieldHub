using System.Security.Cryptography;

namespace AgFieldHub.Core.Domain;

/// <summary>The hash that names originals and API keys: SHA-256 as lower-case hexadecimal.</summary>
public static class ContentHash
{
    public static string Compute(ReadOnlySpan<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content));
}
