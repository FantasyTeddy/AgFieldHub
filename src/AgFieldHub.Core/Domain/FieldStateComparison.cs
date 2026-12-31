namespace AgFieldHub.Core.Domain;

/// <summary>Exact, structural comparison of field states, part by part and point by point.</summary>
/// <remarks>
/// This is not the comparison with a tolerance used for conflict detection (ADR-0016). It checks whether a state was
/// reproduced exactly, for example when derived data is rebuilt from the originals (VER-04).
/// </remarks>
public static class FieldStateComparison
{
    /// <summary>In degrees; 0.5 mm.</summary>
    private const double CalculatedDifference = 5e-9;

    public static bool AreIdentical(FieldState first, FieldState second) =>
        first.Name == second.Name
        && first.Origin == second.Origin
        && AreIdentical(first.Boundary, second.Boundary)
        && first.GuidanceLines.Count == second.GuidanceLines.Count
        && first.GuidanceLines.Zip(second.GuidanceLines).All(pair => AreIdentical(pair.First, pair.Second));

    /// <summary>
    /// The same for a state without guidance lines whose coordinates were calculated. Sine and cosine can differ in the last digit
    /// between operating systems and processors, which can change how a coordinate is rounded.
    /// </summary>
    public static bool AreNearlyIdentical(FieldState first, FieldState second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return first.Name == second.Name
            && AreNear(first.Origin, second.Origin)
            && first.GuidanceLines.Count == 0 && second.GuidanceLines.Count == 0
            && ((first.Boundary is null && second.Boundary is null)
                || (first.Boundary is { } a && second.Boundary is { } b
                    && AreNear(a.Outer, b.Outer)
                    && a.Holes.Count == b.Holes.Count
                    && a.Holes.Zip(b.Holes).All(pair => AreNear(pair.First, pair.Second))));
    }

    private static bool AreNear(IReadOnlyList<GeoPoint> first, IReadOnlyList<GeoPoint> second) =>
        first.Count == second.Count && first.Zip(second).All(pair => AreNear(pair.First, pair.Second));

    private static bool AreNear(GeoPoint first, GeoPoint second) =>
        Math.Abs(first.Latitude - second.Latitude) < CalculatedDifference && Math.Abs(first.Longitude - second.Longitude) < CalculatedDifference;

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
