using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>Reads the field sent with a full upload of the AgShare protocol (<c>UploadFieldDto</c>).</summary>
public sealed class AgShareUploadReader : IFormatReader
{
    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    public string Format => FormatNames.AgShareUpload;

    public FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous)
    {
        // Accept a UTF-8 byte order mark. The original keeps it; only reading skips it.
        if (data.StartsWith(Utf8ByteOrderMark))
        {
            data = data[Utf8ByteOrderMark.Length..];
        }

        UploadFieldDto? upload;
        try
        {
            upload = JsonSerializer.Deserialize<UploadFieldDto>(data, AgShareJsonOptions.Value);
        }
        catch (JsonException exception)
        {
            throw new InvalidFieldDataException("The upload is not valid JSON for a field.", exception);
        }

        if (upload is null)
        {
            throw new InvalidFieldDataException("The upload is empty.");
        }

        if (upload.Origin is null)
        {
            throw new InvalidFieldDataException("The upload has no origin.");
        }

        var state = new FieldState(
            upload.Name ?? string.Empty,
            ToPoint(upload.Origin),
            ToBoundary(upload.Boundary),
            [.. (upload.AbLines ?? []).Select(ToGuidanceLine)]);

        return new FieldReading(state, upload.IsPublic);
    }

    private static Boundary? ToBoundary(PolygonDto? polygon)
    {
        if (polygon?.Outer is not { Count: > 0 } outer)
        {
            return null;
        }

        return new Boundary(ToPoints(outer), [.. (polygon.Holes ?? []).Select(ToPoints)]);
    }

    private static GuidanceLine ToGuidanceLine(GuidanceTrackDto track)
    {
        var points = ToPoints(track.Coords ?? []);
        return new GuidanceLine(track.Name ?? string.Empty, ToType(track.Type, points.Count), points);
    }

    /// <summary>
    /// The protocol knows "AB" and "Curve". Other values are classified by the number of points, as the client
    /// does when it downloads a field. The original keeps the exact value.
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
            throw new InvalidFieldDataException("The upload contains an empty coordinate.");
        }

        return [.. coordinates.Select(ToPoint)];
    }

    private static GeoPoint ToPoint(CoordinateDto coordinate) => new(coordinate.Latitude, coordinate.Longitude);
}
