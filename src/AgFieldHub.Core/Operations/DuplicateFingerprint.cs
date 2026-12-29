using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// A fingerprint of what makes fields possible duplicates (VER-07): the name, compared without case and surrounding spaces,
/// and the boundary. A dismissed pair is checked again when either fingerprint changes.
/// </summary>
public static class DuplicateFingerprint
{
    /// <remarks>
    /// The fingerprints of dismissed pairs are stored, so the hashed text must stay the same in later versions: it is written
    /// here value by value and does not follow changes of the domain model.
    /// </remarks>
    public static string Of(FieldState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var text = new StringBuilder("{\"Name\":").Append(System.Text.Json.JsonSerializer.Serialize(state.Name.Trim().ToUpperInvariant())).Append(",\"Boundary\":");
        if (state.Boundary is { } boundary)
        {
            text.Append("{\"Outer\":");
            AppendRing(text, boundary.Outer);
            text.Append(",\"Holes\":[");
            for (var i = 0; i < boundary.Holes.Count; i++)
            {
                AppendRing(i == 0 ? text : text.Append(','), boundary.Holes[i]);
            }

            text.Append("]}");
        }
        else
        {
            text.Append("null");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Append('}').ToString())));
    }

    private static void AppendRing(StringBuilder text, IReadOnlyList<GeoPoint> ring)
    {
        text.Append('[');
        for (var i = 0; i < ring.Count; i++)
        {
            text.Append(i == 0 ? "" : ",")
                .Append(CultureInfo.InvariantCulture, $"{{\"Latitude\":{ring[i].Latitude:R},\"Longitude\":{ring[i].Longitude:R}}}");
        }

        text.Append(']');
    }
}
