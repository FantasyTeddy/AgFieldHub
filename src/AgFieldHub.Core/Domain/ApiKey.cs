using System.Security.Cryptography;
using System.Text;

namespace AgFieldHub.Core.Domain;

/// <summary>API keys of devices, in the form <c>AgFieldHub-&lt;GUID&gt;</c> (ADR-0018).</summary>
public static class ApiKey
{
    private const string Prefix = "AgFieldHub-";

    /// <summary>Creates a new key from a cryptographically secure random number generator.</summary>
    public static string Generate()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);

        // Mark the random bytes as a version 4 GUID with the RFC 9562 variant.
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        return Prefix + new Guid(bytes).ToString("D");
    }

    /// <summary>
    /// The hash under which a key is stored. Only the hash is ever stored. Keys are compared regardless of letter
    /// case, because they are often typed by hand.
    /// </summary>
    public static string Hash(string key) => ContentHash.Compute(Encoding.UTF8.GetBytes(key.Trim().ToLowerInvariant()));
}
