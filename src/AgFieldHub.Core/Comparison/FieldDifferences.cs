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

    public static IReadOnlyList<PartDifference> Compare(FieldState from, FieldState to)
    {
        var parts = FieldParts.All(from).Concat(FieldParts.All(to)).Distinct(StringComparer.Ordinal);
        var differences = new List<PartDifference>();
        foreach (var part in parts)
        {
            var inFrom = PartCombination.Has(from, part);
            var inTo = PartCombination.Has(to, part);
            if (inFrom && !inTo)
            {
                differences.Add(new PartDifference(part, DifferenceKind.Removed));
            }
            else if (!inFrom && inTo)
            {
                differences.Add(new PartDifference(part, DifferenceKind.Added));
            }
            else if (!PartCombination.AreEqual(part, from, to))
            {
                differences.Add(new PartDifference(part, DifferenceKind.Changed));
            }
        }

        return differences;
    }
}
