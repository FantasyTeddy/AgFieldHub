using AgFieldHub.Core.Domain;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;

namespace AgFieldHub.Core.Comparison;

/// <summary>
/// Compares geometries by shape with a tolerance of 1 cm (ADR-0016, CON-03). Two geometries are equal if no point of
/// either, including the points between vertices, is more than 1 cm from the other.
/// </summary>
public static class ShapeComparison
{
    /// <summary>The largest distance, in metres, at which two geometries count as equal.</summary>
    public const double Tolerance = 0.01;

    // Mean earth radius in metres. The local plane is accurate to far better than 1 cm over the size of a field.
    private const double EarthRadius = 6_371_008.8;

    // Below this length, in metres, a piece of a segment is not split further. The error this allows is half of it.
    private const double SmallestPiece = 0.0001;

    // The most pieces one comparison examines. Real field data needs a small fraction of this. Geometries that would need more,
    // which only constructed input does, count as different: that is the safe side, because it keeps both variants.
    private const int MaximumPieces = 200_000;

    // The most distances one comparison calculates, for the same reason: each piece is compared with every segment near it,
    // and constructed input can have all its segments in one place. A device waits at most 5 seconds for the answer.
    private const int MaximumDistances = 1_000_000;

    public static bool AreEqual(GeoPoint first, GeoPoint second)
    {
        var plane = new LocalPlane(first);
        return plane.ToMetres(first).Distance(plane.ToMetres(second)) <= Tolerance;
    }

    /// <summary>Compares two lines, each given by its points. Direction does not matter.</summary>
    public static bool AreLinesEqual(IReadOnlyList<GeoPoint> first, IReadOnlyList<GeoPoint> second) =>
        AreEqual([first], [second], rings: false);

    /// <summary>Compares two sets of lines, each set as one shape. Order and direction do not matter.</summary>
    public static bool AreLinesEqual(IReadOnlyList<IReadOnlyList<GeoPoint>> first, IReadOnlyList<IReadOnlyList<GeoPoint>> second) =>
        AreEqual(first, second, rings: false);

    /// <summary>
    /// Compares two boundaries. Outer rings are compared with each other, and all holes together with all holes, so the
    /// order of holes, the starting point and the direction of a ring do not matter.
    /// </summary>
    public static bool AreEqual(Boundary? first, Boundary? second) =>
        (first, second) switch
        {
            (null, null) => true,
            (null, _) or (_, null) => false,
            _ => AreEqual([first.Outer], [second.Outer], rings: true) && AreEqual(first.Holes, second.Holes, rings: true),
        };

    private static bool AreEqual(
        IReadOnlyList<IReadOnlyList<GeoPoint>> first, IReadOnlyList<IReadOnlyList<GeoPoint>> second, bool rings)
    {
        var firstPoints = first.Where(line => line.Count > 0).ToList();
        var secondPoints = second.Where(line => line.Count > 0).ToList();
        if (firstPoints.Count == 0 || secondPoints.Count == 0)
        {
            return firstPoints.Count == secondPoints.Count;
        }

        var plane = new LocalPlane(firstPoints[0][0]);
        var firstLines = firstPoints.Select(line => ToMetres(plane, line, rings)).ToList();
        var secondLines = secondPoints.Select(line => ToMetres(plane, line, rings)).ToList();

        return HaveSameExtent(firstLines, secondLines)
            && (MatchPointByPoint(firstLines, secondLines)
                || (IsWithinTolerance(firstLines, secondLines) && IsWithinTolerance(secondLines, firstLines)));
    }

    /// <summary>
    /// Points in metres. Rings are closed exactly once: clients may or may not repeat the first point at the end, and a
    /// download and upload round trip can add the repetition again (protocol document, section 11).
    /// </summary>
    private static Coordinate[] ToMetres(LocalPlane plane, IReadOnlyList<GeoPoint> points, bool ring)
    {
        var count = points.Count;
        while (ring && count > 1 && points[0] == points[count - 1])
        {
            count--;
        }

        var result = points.Take(count).Select(plane.ToMetres);
        return ring && count > 1 ? [.. result, plane.ToMetres(points[0])] : [.. result];
    }

    /// <summary>
    /// Shapes within the tolerance of each other reach equally far in each direction. This tells different lines apart without
    /// an index, when a field has many. Twice the tolerance leaves room for rounding.
    /// </summary>
    private static bool HaveSameExtent(List<Coordinate[]> first, List<Coordinate[]> second)
    {
        var (a, b) = (Extent(first), Extent(second));
        return Math.Abs(a.MinX - b.MinX) <= 2 * Tolerance && Math.Abs(a.MaxX - b.MaxX) <= 2 * Tolerance
            && Math.Abs(a.MinY - b.MinY) <= 2 * Tolerance && Math.Abs(a.MaxY - b.MaxY) <= 2 * Tolerance;
    }

    private static Envelope Extent(List<Coordinate[]> lines)
    {
        var extent = new Envelope();
        foreach (var point in lines.SelectMany(line => line))
        {
            extent.ExpandToInclude(point);
        }

        return extent;
    }

    /// <summary>The shortcut of ADR-0016: the point lists already match point by point.</summary>
    private static bool MatchPointByPoint(List<Coordinate[]> first, List<Coordinate[]> second) =>
        first.Count == second.Count
        && first.Zip(second).All(pair =>
            pair.First.Length == pair.Second.Length
            && pair.First.Zip(pair.Second).All(points => points.First.Distance(points.Second) <= Tolerance));

    /// <summary>Whether every point of <paramref name="lines"/> is within the tolerance of <paramref name="other"/>.</summary>
    private static bool IsWithinTolerance(List<Coordinate[]> lines, List<Coordinate[]> other)
    {
        var index = new STRtree<LineSegment>();
        foreach (var segment in other.SelectMany(Segments))
        {
            index.Insert(new Envelope(segment.P0, segment.P1), segment);
        }

        index.Build();
        var budget = new Budget();
        return lines.SelectMany(Segments).All(segment => IsWithinTolerance(segment.P0, segment.P1, index, budget));
    }

    /// <summary>The segments of a line. A line of a single point is one segment of length zero.</summary>
    private static IEnumerable<LineSegment> Segments(Coordinate[] line)
    {
        if (line.Length == 1)
        {
            yield return new LineSegment(line[0], line[0]);
        }

        for (var i = 1; i < line.Length; i++)
        {
            yield return new LineSegment(line[i - 1], line[i]);
        }
    }

    /// <summary>
    /// Whether every point of the segment from <paramref name="start"/> to <paramref name="end"/> is within the tolerance of
    /// the indexed segments. The distance to a single segment is convex along a straight line, so a piece whose ends are both
    /// within the tolerance of the same segment lies within it completely. Other pieces are halved until they are tiny.
    /// </summary>
    private static bool IsWithinTolerance(Coordinate start, Coordinate end, STRtree<LineSegment> index, Budget budget)
    {
        if (--budget.Remaining < 0)
        {
            return false;
        }

        var envelope = new Envelope(start, end);
        envelope.ExpandBy(Tolerance);
        var candidates = index.Query(envelope);
        budget.RemainingDistances -= candidates.Count;
        if (budget.RemainingDistances < 0)
        {
            return false;
        }

        var startNear = false;
        var endNear = false;
        foreach (var candidate in candidates)
        {
            var startWithin = candidate.Distance(start) <= Tolerance;
            var endWithin = candidate.Distance(end) <= Tolerance;
            if (startWithin && endWithin)
            {
                return true;
            }

            startNear |= startWithin;
            endNear |= endWithin;
        }

        if (!startNear || !endNear)
        {
            return false;
        }

        if (start.Distance(end) <= SmallestPiece)
        {
            return true;
        }

        var middle = new Coordinate((start.X + end.X) / 2, (start.Y + end.Y) / 2);
        return IsWithinTolerance(start, middle, index, budget) && IsWithinTolerance(middle, end, index, budget);
    }

    /// <summary>What a comparison may still examine.</summary>
    private sealed class Budget
    {
        public int Remaining { get; set; } = MaximumPieces;

        public int RemainingDistances { get; set; } = MaximumDistances;
    }

    /// <summary>A plane in metres around a reference point (equirectangular projection).</summary>
    private sealed class LocalPlane(GeoPoint reference)
    {
        private const double MetresPerDegree = Math.PI / 180 * EarthRadius;

        private readonly double _metresPerDegreeLongitude = MetresPerDegree * Math.Cos(reference.Latitude * Math.PI / 180);

        public Coordinate ToMetres(GeoPoint point) =>
            new(
                (point.Longitude - reference.Longitude) * _metresPerDegreeLongitude,
                (point.Latitude - reference.Latitude) * MetresPerDegree);
    }
}
