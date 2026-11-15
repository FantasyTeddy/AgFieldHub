using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using static AgFieldHub.Formats.AgShareJson.AgShareJsonReading;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>
/// Reads a guidance line sent alone (<c>PUT /api/fields/{id}/ablines</c>, <c>GuidanceTrackDto</c>). It replaces the lines of
/// the same name, in the place of the first of them, or is added if there is none.
/// </summary>
public sealed class AgShareGuidanceLineReader : IFormatReader
{
    public string Format => FormatNames.AgShareGuidanceLine;

    public FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        var line = ToGuidanceLine(Parse<GuidanceTrackDto>(data, "guidance line"));

        var lines = new List<GuidanceLine>();
        var replaced = false;
        foreach (var existing in previous.GuidanceLines)
        {
            if (existing.Name != line.Name)
            {
                lines.Add(existing);
            }
            else if (!replaced)
            {
                lines.Add(line);
                replaced = true;
            }
        }

        if (!replaced)
        {
            lines.Add(line);
        }

        return new FieldReading(previous with { GuidanceLines = lines }, IsPublic: null, [FieldParts.GuidanceLine(line.Name)]);
    }
}
