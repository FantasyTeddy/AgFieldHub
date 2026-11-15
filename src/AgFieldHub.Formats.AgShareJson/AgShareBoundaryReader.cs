using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using static AgFieldHub.Formats.AgShareJson.AgShareJsonReading;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>Reads a boundary sent alone (<c>PATCH /api/fields/{id}/boundary</c>, <c>PolygonDto</c>), which replaces the boundary.</summary>
public sealed class AgShareBoundaryReader : IFormatReader
{
    public string Format => FormatNames.AgShareBoundary;

    public FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        var polygon = Parse<PolygonDto>(data, "boundary");
        return new FieldReading(previous with { Boundary = ToBoundary(polygon) }, IsPublic: null, [FieldParts.Boundary]);
    }
}
