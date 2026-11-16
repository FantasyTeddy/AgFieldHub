using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Comparison;

/// <summary>
/// A guidance line sent directly after a request that confirmed a line of the same name is added to the lines of that name,
/// even if the name has a single line (ADR-0033).
/// </summary>
public static class GuidanceLineAddition
{
    /// <summary>
    /// The state of a change-only reading, with the lines of the changed names added to the lines the previous state has under
    /// these names instead of replacing them. Lines that match one of them are not added again.
    /// </summary>
    /// <param name="reading">The reading of the guidance line, applied to <paramref name="previous"/>.</param>
    /// <param name="previous">The state the reading was applied to.</param>
    public static FieldReading Apply(FieldReading reading, FieldState previous)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(previous);
        var changed = reading.ChangedParts ?? [];
        var before = FieldParts.GuidanceLinesByKey(previous);
        var added = reading.State.GuidanceLines
            .Where(line => changed.Contains(FieldParts.GuidanceLine(line.Name)))
            .Where(line => !before.TryGetValue(FieldParts.GuidanceLine(line.Name), out var existing)
                || !existing.Any(other => ShapeComparison.AreLinesEqual(other.Points, line.Points)))
            .ToList();
        return reading with { State = reading.State with { GuidanceLines = [.. previous.GuidanceLines, .. added] } };
    }
}
