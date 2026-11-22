using System.Security.Cryptography;
using System.Text;

namespace AgFieldHub.Core.Domain;

/// <summary>
/// An invitation to create an account with one email address (ACC-02, ACC-05). Only the hash of its token is stored, like
/// API keys (ADR-0018): the link exists in readable form only when it is made.
/// </summary>
public sealed class Invitation
{
    /// <summary>How long an invitation link is valid (user's choice, M4).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public required Guid Id { get; init; }

    /// <summary>The address the account is created with; the invited person cannot change it.</summary>
    public required string Email { get; init; }

    /// <summary>The address in upper case, to find an invitation regardless of letter case.</summary>
    public required string NormalizedEmail { get; init; }

    public static string Normalize(string email) => email.Trim().ToUpperInvariant();

    public required string TokenHash { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; set; }

    /// <summary>
    /// The admin who made it; null once that admin's account is deleted. The invitation stays valid (user's choice after the
    /// review of M4 part 3).
    /// </summary>
    public required Guid? CreatedBy { get; set; }

    /// <summary>A new token: 32 random bytes, written for use in an address.</summary>
    public static string NewToken()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static string Hash(string token) => ContentHash.Compute(Encoding.UTF8.GetBytes(token.Trim()));
}
