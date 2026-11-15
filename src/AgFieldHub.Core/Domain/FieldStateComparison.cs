namespace AgFieldHub.Core.Domain;

/// <summary>Exact, structural comparison of field states, part by part and point by point.</summary>
/// <remarks>
/// This is not the comparison with a tolerance used for conflict detection (ADR-0016). It checks whether a state was
/// reproduced exactly, for example when derived data is rebuilt from the originals (VER-04).
/// </remarks>
public static class FieldStateComparison
{
    public static bool AreIdentical(FieldState first, FieldState second) =>
        first.Name == second.Name
        && first.Origin == second.Origin
        && AreIdentical(first.Boundary, second.Boundary)
        && first.GuidanceLines.Count == second.GuidanceLines.Count
        && first.GuidanceLines.Zip(second.GuidanceLines).All(pair => AreIdentical(pair.First, pair.Second));

    private static bool AreIdentical(Boundary? first, Boundary? second) =>
        (first, second) switch
        {
            (null, null) => true,
            (null, _) or (_, null) => false,
            _ => first.Outer.SequenceEqual(second.Outer)
                && first.Holes.Count == second.Holes.Count
                && first.Holes.Zip(second.Holes).All(pair => pair.First.SequenceEqual(pair.Second)),
        };

    private static bool AreIdentical(GuidanceLine first, GuidanceLine second) =>
        first.Name == second.Name && first.Type == second.Type && first.Points.SequenceEqual(second.Points);
}
