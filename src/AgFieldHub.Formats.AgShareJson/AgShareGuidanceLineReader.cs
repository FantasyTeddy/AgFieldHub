using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using static AgFieldHub.Formats.AgShareJson.AgShareJsonReading;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>
/// Reads a guidance line sent alone (<c>PUT /api/fields/{id}/ablines</c>, <c>GuidanceTrackDto</c>). It replaces the line of
/// the same name, or is added if there is none.
/// </summary>
public sealed class AgShareGuidanceLineReader : IFormatReader
{
    public string Format => FormatNames.AgShareGuidanceLine;

    public FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        var line = ToGuidanceLine(Parse<GuidanceTrackDto>(data, "guidance line"));

        var lines = previous.GuidanceLines.ToList();
        var index = lines.FindIndex(existing => existing.Name == line.Name);
        if (index >= 0)
        {
            lines[index] = line;
        }
        else
        {
            lines.Add(line);
        }

        return new FieldReading(previous with { GuidanceLines = lines }, IsPublic: null);
    }
}
