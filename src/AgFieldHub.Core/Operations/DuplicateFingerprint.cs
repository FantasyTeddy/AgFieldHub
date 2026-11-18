using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// A fingerprint of what makes fields possible duplicates (VER-07): the name, compared without case and surrounding spaces,
/// and the boundary. A dismissed pair is checked again when either fingerprint changes.
/// </summary>
public static class DuplicateFingerprint
{
    public static string Of(FieldState state) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { Name = state.Name.Trim().ToUpperInvariant(), state.Boundary }))));
}
