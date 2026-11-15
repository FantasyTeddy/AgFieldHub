using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>Parsing and conversion shared by the readers of AgShare requests.</summary>
internal static class AgShareJsonReading
{
    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>Parses a request body. A UTF-8 byte order mark is accepted; the original keeps it, only reading skips it.</summary>
    /// <exception cref="InvalidFieldDataException">The data is not valid JSON of the expected structure.</exception>
    public static T Parse<T>(ReadOnlySpan<byte> data, string description)
        where T : class
    {
        if (data.StartsWith(Utf8ByteOrderMark))
        {
            data = data[Utf8ByteOrderMark.Length..];
        }

        try
        {
            return JsonSerializer.Deserialize<T>(data, AgShareJsonOptions.Value)
                ?? throw new InvalidFieldDataException($"The {description} is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidFieldDataException($"The {description} is not valid JSON.", exception);
        }
    }

    /// <summary>A boundary without points is no boundary.</summary>
    public static Boundary? ToBoundary(PolygonDto? polygon)
    {
        if (polygon?.Outer is not { Count: > 0 } outer)
        {
            return null;
        }

        return new Boundary(ToPoints(outer), [.. (polygon.Holes ?? []).Select(ToPoints)]);
    }

    public static GuidanceLine ToGuidanceLine(GuidanceTrackDto track)
    {
        var points = ToPoints(track.Coords ?? []);
        return new GuidanceLine(track.Name ?? string.Empty, ToType(track.Type, points.Count), points);
    }

    public static GeoPoint ToPoint(CoordinateDto coordinate) => new(coordinate.Latitude, coordinate.Longitude);

    /// <summary>
    /// The protocol knows "AB" and "Curve". Other values are classified by the number of points, as the client does when it
    /// downloads a field. The original keeps the exact value.
    /// </summary>
    private static GuidanceLineType ToType(string? type, int pointCount) => type?.ToUpperInvariant() switch
    {
        "AB" => GuidanceLineType.AB,
        "CURVE" => GuidanceLineType.Curve,
        _ => pointCount > 2 ? GuidanceLineType.Curve : GuidanceLineType.AB,
    };

    private static List<GeoPoint> ToPoints(List<CoordinateDto> coordinates)
    {
        if (coordinates.Any(coordinate => coordinate is null))
        {
            throw new InvalidFieldDataException("The data contains an empty coordinate.");
        }

        return [.. coordinates.Select(ToPoint)];
    }
}
