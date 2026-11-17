using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Comparison;

/// <summary>How a part differs between two states of a field.</summary>
public enum DifferenceKind
{
    /// <summary>The part exists only in the second state.</summary>
    Added,

    /// <summary>The part exists only in the first state.</summary>
    Removed,

    /// <summary>The part exists in both states with different values.</summary>
    Changed,
}

/// <summary>A part that differs between two states.</summary>
public sealed record PartDifference(string Part, DifferenceKind Kind);

/// <summary>
/// The parts in which two states differ, with the tolerance of CON-03, so that the web interface shows the same changes that
/// synchronisation sees (UI-05).
/// </summary>
public static class FieldDifferences
{
    /// <summary>The parts of the first version of a field: each part it has is added.</summary>
    public static IReadOnlyList<PartDifference> Added(FieldState state) =>
        [.. FieldParts.All(state)
            .Where(part => PartCombination.Has(state, part))
            .Select(part => new PartDifference(part, DifferenceKind.Added))];

    /// <remarks>
    /// The comparisons are those of <see cref="PartCombination.AreEqual"/>; the guidance lines of each state are grouped by
    /// name once, so that comparing states with many lines stays fast.
    /// </remarks>
    public static IReadOnlyList<PartDifference> Compare(FieldState from, FieldState to)
    {
        var differences = new List<PartDifference>();
        if (from.Name != to.Name)
        {
            differences.Add(new PartDifference(FieldParts.Name, DifferenceKind.Changed));
        }

        if (!ShapeComparison.AreEqual(from.Origin, to.Origin))
        {
            differences.Add(new PartDifference(FieldParts.Origin, DifferenceKind.Changed));
        }

        Add(differences, FieldParts.Boundary, from.Boundary, to.Boundary, ShapeComparison.AreEqual);

        var fromLines = FieldParts.GuidanceLinesByKey(from);
        var toLines = FieldParts.GuidanceLinesByKey(to);
        foreach (var part in fromLines.Keys.Concat(toLines.Keys).Distinct(StringComparer.Ordinal))
        {
            Add(
                differences,
                part,
                fromLines.GetValueOrDefault(part),
                toLines.GetValueOrDefault(part),
                (first, second) => ShapeComparison.AreLinesEqual(
                    [.. first.Select(line => line.Points)], [.. second.Select(line => line.Points)]));
        }

        return differences;
    }

    private static void Add<T>(List<PartDifference> differences, string part, T? from, T? to, Func<T, T, bool> areEqual)
        where T : class
    {
        if (from is not null && to is null)
        {
            differences.Add(new PartDifference(part, DifferenceKind.Removed));
        }
        else if (from is null && to is not null)
        {
            differences.Add(new PartDifference(part, DifferenceKind.Added));
        }
        else if (from is not null && to is not null && !areEqual(from, to))
        {
            differences.Add(new PartDifference(part, DifferenceKind.Changed));
        }
    }
}
