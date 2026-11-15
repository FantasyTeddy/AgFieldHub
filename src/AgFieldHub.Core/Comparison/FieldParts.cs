using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Comparison;

/// <summary>
/// The parts of a field that are compared and combined on their own (ADR-0008, CON-02): the name, the origin, the
/// boundary, and each guidance line, identified by its name.
/// </summary>
public static class FieldParts
{
    public const string Name = "name";

    public const string Origin = "origin";

    public const string Boundary = "boundary";

    private const string GuidanceLinePrefix = "line:";

    /// <summary>
    /// The keys of the guidance lines, in their order. A line is identified by its name. If several lines share a name, the
    /// second and later ones are told apart by their position among the lines of that name.
    /// </summary>
    public static IReadOnlyList<string> GuidanceLineKeys(IReadOnlyList<GuidanceLine> lines)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var keys = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            var occurrence = seen[line.Name] = seen.GetValueOrDefault(line.Name) + 1;
            keys.Add(occurrence == 1 ? GuidanceLinePrefix + line.Name : $"{GuidanceLinePrefix}{line.Name}#{occurrence}");
        }

        return keys;
    }

    /// <summary>The guidance lines of a state by their keys.</summary>
    public static Dictionary<string, GuidanceLine> GuidanceLinesByKey(FieldState state) =>
        GuidanceLineKeys(state.GuidanceLines)
            .Zip(state.GuidanceLines)
            .ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);
}
