using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using static AgFieldHub.Formats.AgShareJson.AgShareJsonReading;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>
/// Reads a guidance line sent alone (<c>PUT /api/fields/{id}/ablines</c>, <c>GuidanceTrackDto</c>), as a change of the lines of
/// its name. Parallel lines can share a name, and the develop client sends each of them alone, so a line is never removed
/// (ADR-0032): if a line of that name has the same geometry, nothing changes; if the name has one line, it is replaced; if it has
/// several and none matches, the line is added. A name that is not used yet adds the line.
/// </summary>
public sealed class AgShareGuidanceLineReader : IFormatReader
{
    public string Format => FormatNames.AgShareGuidanceLine;

    public FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        var line = ToGuidanceLine(Parse<GuidanceTrackDto>(data, "guidance line"));
        var changed = new[] { FieldParts.GuidanceLine(line.Name) };

        var sameName = previous.GuidanceLines.Where(existing => existing.Name == line.Name).ToList();
        if (sameName.Any(existing => ShapeComparison.AreLinesEqual(existing.Points, line.Points)))
        {
            return new FieldReading(previous, IsPublic: null, changed);
        }

        var lines = sameName.Count == 1
            ? [.. previous.GuidanceLines.Select(existing => existing.Name == line.Name ? line : existing)]
            : previous.GuidanceLines.Append(line).ToList();
        return new FieldReading(previous with { GuidanceLines = lines }, IsPublic: null, changed);
    }
}
