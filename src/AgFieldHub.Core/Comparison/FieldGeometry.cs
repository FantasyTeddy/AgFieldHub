using AgFieldHub.Core.Domain;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Operation.OverlayNG;

namespace AgFieldHub.Core.Comparison;

/// <summary>Areas and overlaps of field boundaries, in square metres.</summary>
/// <remarks>
/// Coordinates are converted to metres in a local plane around the boundaries (equirectangular), as for the shape comparison.
/// Fields are small, so the error is well below what matters for showing an area or finding overlapping fields.
/// </remarks>
public static class FieldGeometry
{
    /// <summary>
    /// Two boundaries overlap if their common area is more than this share of the smaller one. Neighbouring fields that
    /// share an edge, or whose edges were recorded a little apart, do not overlap.
    /// </summary>
    public const double OverlapShare = 0.05;

    /// <summary>
    /// Two boundaries are the same if their common area is at least this share of the larger one. AgOpenGPS moves the points of a
    /// boundary when it sends it back, so the points themselves cannot be compared (IO-07).
    /// </summary>
    public const double SameShare = 0.98;

    // Repairing a boundary that crosses itself, and finding the common area of two, takes time and memory for each crossing.
    // A recorded boundary crosses itself a few times at most. One with more crossings, or with so many long segments that
    // looking for them takes too long, is only constructed input: its area is calculated without the repair, and it is not
    // compared with other fields.
    private const int MaximumOwnCrossings = 100;
    private const int MaximumCommonCrossings = 20_000;
    private const int MaximumChecks = 4_000_000;

    private const double MetresPerDegreeLatitude = 111_320;

    private static readonly GeometryFactory Factory = new();

    /// <summary>The area inside the outer ring and outside the holes.</summary>
    public static double Area(Boundary boundary)
    {
        var polygon = ToPolygon(boundary, ReferenceLatitude(boundary), out var tangled);
        return polygon is null ? 0
            : tangled ? Math.Max(0, Area(polygon.Shell) - polygon.Holes.Sum(Area))
            : Valid(polygon).Area;
    }

    /// <summary>Whether two boundaries cover a common area of more than <see cref="OverlapShare"/> of the smaller one.</summary>
    public static bool Overlap(Boundary first, Boundary second) =>
        Compare(first, second) is { } areas && areas.Common > OverlapShare * Math.Min(areas.First, areas.Second);

    /// <summary>Whether two boundaries enclose the same area, up to <see cref="SameShare"/>.</summary>
    public static bool AreSame(Boundary first, Boundary second) =>
        Compare(first, second) is { } areas && areas.Common >= SameShare * Math.Max(areas.First, areas.Second);

    /// <summary>The areas of two boundaries and their common area, or null if they are apart or cannot be compared.</summary>
    private static (double First, double Second, double Common)? Compare(Boundary first, Boundary second)
    {
        var latitude = (ReferenceLatitude(first) + ReferenceLatitude(second)) / 2;
        var firstPolygon = ToPolygon(first, latitude, out var firstTangled);
        var secondPolygon = ToPolygon(second, latitude, out var secondTangled);
        if (firstPolygon is null || secondPolygon is null || firstTangled || secondTangled
            || !firstPolygon.EnvelopeInternal.Intersects(secondPolygon.EnvelopeInternal)
            || HasMoreCrossings(Segments(firstPolygon), Segments(secondPolygon), MaximumCommonCrossings))
        {
            return null;
        }

        var a = Valid(firstPolygon);
        var b = Valid(secondPolygon);
        if (Math.Min(a.Area, b.Area) <= 0)
        {
            return null;
        }

        try
        {
            // The robust overlay handles nearly collinear rings that the classic one can fail on.
            return (a.Area, b.Area, OverlayNGRobust.Overlay(a, b, SpatialFunction.Intersection).Area);
        }
        catch (TopologyException)
        {
            // A boundary that cannot be compared is not marked; the field list must still work.
            return null;
        }
    }

    /// <summary>Whether polygons cross themselves or each other so often that checking and repairing them takes too much time and memory.</summary>
    public static bool IsTangled(IEnumerable<Polygon> polygons)
    {
        List<LineSegment> segments = [.. polygons.SelectMany(Segments)];
        return HasMoreCrossings(segments, segments, MaximumOwnCrossings);
    }

    private static double ReferenceLatitude(Boundary boundary) =>
        boundary.Outer.Count == 0 ? 0 : boundary.Outer.Average(point => point.Latitude);

    /// <summary>The boundary as a polygon in metres, or null if it has too few points.</summary>
    /// <param name="boundary">The boundary.</param>
    /// <param name="referenceLatitude">The latitude of the local plane.</param>
    /// <param name="tangled">Whether the polygon crosses itself so often that it must not be repaired.</param>
    private static Polygon? ToPolygon(Boundary boundary, double referenceLatitude, out bool tangled)
    {
        tangled = false;
        var shell = ToRing(boundary.Outer, referenceLatitude);
        if (shell is null)
        {
            return null;
        }

        var holes = boundary.Holes.Select(hole => ToRing(hole, referenceLatitude)).OfType<LinearRing>().ToArray();
        var polygon = Factory.CreatePolygon(shell, holes);
        tangled = IsTangled([polygon]);
        return polygon;
    }

    /// <summary>Recorded boundaries can cross themselves; making them valid keeps area and intersection well defined.</summary>
    private static Geometry Valid(Polygon polygon) =>
        polygon.IsValid ? polygon : NetTopologySuite.Geometries.Utilities.GeometryFixer.Fix(polygon);

    private static double Area(LineString ring) => NetTopologySuite.Algorithm.Area.OfRing(ring.CoordinateSequence);

    private static List<LineSegment> Segments(Polygon polygon) =>
        [.. new[] { polygon.Shell }.Concat(polygon.Holes)
            .SelectMany(ring => ring.Coordinates.Zip(ring.Coordinates.Skip(1), (start, end) => new LineSegment(start, end)))];

    /// <summary>
    /// Whether the segments cross more often than <paramref name="maximum"/>, or so many are close to each other that counting
    /// the crossings takes too long. Segments that only touch at an end do not count.
    /// </summary>
    private static bool HasMoreCrossings(List<LineSegment> segments, List<LineSegment> others, int maximum)
    {
        var index = new STRtree<LineSegment>();
        foreach (var other in others)
        {
            index.Insert(new Envelope(other.P0, other.P1), other);
        }

        index.Build();
        // Within one set of segments, each crossing is found from both of its segments.
        var remaining = ReferenceEquals(segments, others) ? 2 * maximum : maximum;
        var checks = MaximumChecks;
        var intersector = new RobustLineIntersector();
        foreach (var segment in segments)
        {
            var candidates = index.Query(new Envelope(segment.P0, segment.P1));
            checks -= candidates.Count;
            if (checks < 0)
            {
                return true;
            }

            foreach (var candidate in candidates)
            {
                intersector.ComputeIntersection(segment.P0, segment.P1, candidate.P0, candidate.P1);
                if (intersector.IsProper && --remaining < 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static LinearRing? ToRing(IReadOnlyList<GeoPoint> points, double referenceLatitude)
    {
        var metresPerDegreeLongitude = MetresPerDegreeLatitude * Math.Cos(referenceLatitude * Math.PI / 180);
        var coordinates = points
            .Select(point => new Coordinate(point.Longitude * metresPerDegreeLongitude, point.Latitude * MetresPerDegreeLatitude))
            .ToList();
        if (coordinates.Count > 0 && !coordinates[0].Equals2D(coordinates[^1]))
        {
            coordinates.Add(coordinates[0].Copy());
        }

        return coordinates.Count < 4 ? null : Factory.CreateLinearRing([.. coordinates]);
    }
}
