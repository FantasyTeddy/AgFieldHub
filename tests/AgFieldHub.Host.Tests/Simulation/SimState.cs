using System.Collections.Immutable;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>
/// A field as the simulation sees it: each part ("name", "boundary", "line:N1", ...) holds a value key, or is missing. Every
/// edit creates a new, unique value key, so values can be compared exactly and traced back to the edit that created them.
/// Parallel lines can share a name: a line part holds the keys of all lines of its name, ordered and joined by "+".
/// </summary>
public sealed record SimState(ImmutableSortedDictionary<string, string> Parts)
{
    public const string Name = "name";

    public const string Boundary = "boundary";

    public const string Origin = "origin";

    public const string LinePrefix = "line:";

    public static SimState Empty { get; } = new(ImmutableSortedDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal));

    public string? this[string part] => Parts.GetValueOrDefault(part);

    public IEnumerable<string> LineNames => Parts.Keys.Where(part => part.StartsWith(LinePrefix, StringComparison.Ordinal)).Select(part => part[LinePrefix.Length..]);

    /// <summary>The keys of the lines in the value of a line part.</summary>
    public static IReadOnlyList<string> Lines(string? value) => value is null ? [] : value.Split('+');

    /// <summary>The value of a line part with the given lines, or null if there are none. Order and repetitions do not matter.</summary>
    public static string? JoinLines(IEnumerable<string> lines)
    {
        var list = lines.Distinct(StringComparer.Ordinal).OrderBy(SimGeometry.Index).ToList();
        return list.Count == 0 ? null : string.Join('+', list);
    }

    public SimState With(string part, string? value) =>
        new(value is null ? Parts.Remove(part) : Parts.SetItem(part, value));

    public bool Equals(SimState? other) => other is not null && Parts.SequenceEqual(other.Parts);

    public override int GetHashCode() => Parts.Count;

    public override string ToString() => string.Join(", ", Parts.Select(pair => $"{pair.Key}={pair.Value}"));

    /// <summary>All parts present in any of the states.</summary>
    public static IEnumerable<string> AllParts(params SimState?[] states) =>
        states.Where(state => state is not null).SelectMany(state => state!.Parts.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
}

/// <summary>Converts simulation states to the field data the AgShare API carries, and back.</summary>
public static class SimGeometry
{
    private const double Latitude = 47.4;
    private const double Longitude = 8.5;
    private const double MetresPerDegree = Math.PI / 180 * 6_371_008.8;

    public static FieldState ToFieldState(SimState state)
    {
        var lines = state.LineNames
            .SelectMany(name => SimState.Lines(state[SimState.LinePrefix + name]).Select(key =>
                new GuidanceLine(name, GuidanceLineType.AB, LinePoints(Index(key)))))
            .ToList();
        // Boundaries with an odd index have a hole, so that holes take part in the comparison.
        var boundary = state[SimState.Boundary] is { } key
            ? new Boundary(Square(Index(key)), Index(key) % 2 == 1 ? [Hole(Index(key))] : [])
            : null;
        var origin = state[SimState.Origin] is { } originKey ? At(Index(originKey), 0) : At(0, 0);
        return new FieldState(state[SimState.Name] ?? string.Empty, origin, boundary, lines);
    }

    public static SimState FromFieldState(FieldState field)
    {
        var state = SimState.Empty
            .With(SimState.Name, field.Name.Length == 0 ? null : field.Name)
            .With(SimState.Origin, $"origin#{(int)Math.Round(East(field.Origin))}");
        if (field.Boundary is { } boundary)
        {
            state = state.With(SimState.Boundary, $"boundary#{(int)Math.Round(East(boundary.Outer[1]) - 50)}");
        }

        foreach (var group in field.GuidanceLines.GroupBy(line => line.Name, StringComparer.Ordinal))
        {
            state = state.With(
                SimState.LinePrefix + group.Key,
                SimState.JoinLines(group.Select(line => $"line#{(int)Math.Round(North(line.Points[0]) / 3)}")));
        }

        return state;
    }

    /// <summary>The number in a value key such as "boundary#7".</summary>
    public static int Index(string key) => int.Parse(key[(key.IndexOf('#', StringComparison.Ordinal) + 1)..], System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A closed square ring whose side is 50 m plus the index, so every index gives a clearly different boundary.</summary>
    private static List<GeoPoint> Square(int index)
    {
        var side = 50.0 + index;
        return [At(0, 0), At(side, 0), At(side, side), At(0, side), At(0, 0)];
    }

    /// <summary>A small square hole inside the boundary, 10 m from its corner.</summary>
    private static List<GeoPoint> Hole(int index)
    {
        var side = 5.0 + (index % 7);
        return [At(10, 10), At(10 + side, 10), At(10 + side, 10 + side), At(10, 10 + side), At(10, 10)];
    }

    /// <summary>An east-west AB line, 3 m further north for each index.</summary>
    private static List<GeoPoint> LinePoints(int index) => [At(0, 3.0 * index), At(100, 3.0 * index)];

    private static GeoPoint At(double east, double north) =>
        new(Latitude + (north / MetresPerDegree), Longitude + (east / (MetresPerDegree * Math.Cos(Latitude * Math.PI / 180))));

    private static double East(GeoPoint point) => (point.Longitude - Longitude) * MetresPerDegree * Math.Cos(Latitude * Math.PI / 180);

    private static double North(GeoPoint point) => (point.Latitude - Latitude) * MetresPerDegree;
}
