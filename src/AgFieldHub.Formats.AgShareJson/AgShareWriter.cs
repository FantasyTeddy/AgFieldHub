using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>Writes the responses of the AgShare protocol (<c>GetFieldDto</c> and lists of <c>GetOwnFieldDto</c>).</summary>
public sealed class AgShareWriter : IFormatWriter
{
    public string Format => FormatNames.AgShare;

    public byte[] WriteField(FieldSnapshot field)
    {
        var state = field.State;
        var boundaries = state.Boundary is null
            ? []
            : new List<List<CoordinateDto>> { ToCoordinates(state.Boundary.Outer) }
                .Concat(state.Boundary.Holes.Select(ToCoordinates))
                .ToList();

        var dto = new GetFieldDto(
            field.ExternalId,
            state.Name,
            field.IsPublic,
            field.CreatedAt,
            state.Origin.Latitude,
            state.Origin.Longitude,
            boundaries,
            [.. state.GuidanceLines.Select(ToTrack)]);

        return JsonSerializer.SerializeToUtf8Bytes(dto, AgShareJsonOptions.Value);
    }

    public byte[] WriteFieldList(IReadOnlyList<FieldSummary> fields)
    {
        var dtos = fields
            .Select(field => new GetOwnFieldDto(
                field.ExternalId,
                field.Name,
                field.Origin.Latitude,
                field.Origin.Longitude,
                field.CreatedAt,
                field.IsPublic))
            .ToList();

        return JsonSerializer.SerializeToUtf8Bytes(dtos, AgShareJsonOptions.Value);
    }

    private static GuidanceTrackDto ToTrack(GuidanceLine line) =>
        new(line.Name, line.Type == GuidanceLineType.AB ? "AB" : "Curve", ToCoordinates(line.Points));

    private static List<CoordinateDto> ToCoordinates(IReadOnlyList<GeoPoint> points) =>
        [.. points.Select(point => new CoordinateDto(point.Latitude, point.Longitude))];
}
