using System.Runtime.CompilerServices;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Comparison;

/// <summary>
/// The parts of a field that are compared and combined on their own (ADR-0008, CON-02): the name, the origin, the
/// boundary, and each guidance line, identified by its name.
/// </summary>
/// <remarks>
/// Clients identify guidance lines only by their name: a change-only request replaces or deletes "the line of this name".
/// If several lines share a name, they therefore form one part together.
/// </remarks>
public static class FieldParts
{
    public const string Name = "name";

    public const string Origin = "origin";

    public const string Boundary = "boundary";

    /// <summary>Not a part of the state: the field as a whole, for example when it is restored from the trash (ADR-0032).</summary>
    public const string Field = "field";

    private const string GuidanceLinePrefix = "line:";

    /// <summary>The key of the part formed by the guidance lines of a name.</summary>
    public static string GuidanceLine(string name) => GuidanceLinePrefix + name;

    /// <summary>The guidance lines of a state, grouped by their part key, in the order in which each name first appears.</summary>
    /// <remarks>
    /// A comparison asks for them once per part. States never change, so they are grouped once: otherwise the time would grow
    /// with the square of the number of lines.
    /// </remarks>
    public static IReadOnlyDictionary<string, IReadOnlyList<GuidanceLine>> GuidanceLinesByKey(FieldState state) =>
        Groups.GetValue(state, static each => Group(each.GuidanceLines));

    private static readonly ConditionalWeakTable<FieldState, IReadOnlyDictionary<string, IReadOnlyList<GuidanceLine>>> Groups = [];

    private static Dictionary<string, IReadOnlyList<GuidanceLine>> Group(IReadOnlyList<GuidanceLine> lines)
    {
        var groups = new Dictionary<string, IReadOnlyList<GuidanceLine>>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var key = GuidanceLine(line.Name);
            if (!groups.TryGetValue(key, out var group))
            {
                groups[key] = group = new List<GuidanceLine>();
            }

            ((List<GuidanceLine>)group).Add(line);
        }

        return groups;
    }

    /// <summary>The keys of all parts of a state.</summary>
    public static IEnumerable<string> All(FieldState state) =>
        new[] { Name, Origin, Boundary }.Concat(GuidanceLinesByKey(state).Keys);
}
