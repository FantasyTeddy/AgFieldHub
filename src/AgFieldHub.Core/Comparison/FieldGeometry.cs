using AgFieldHub.Core.Domain;
using NetTopologySuite.Geometries;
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

    private const double MetresPerDegreeLatitude = 111_320;

    private static readonly GeometryFactory Factory = new();

    /// <summary>The area inside the outer ring and outside the holes.</summary>
    public static double Area(Boundary boundary) => ToPolygon(boundary, ReferenceLatitude(boundary))?.Area ?? 0;

    /// <summary>Whether two boundaries cover a common area of more than <see cref="OverlapShare"/> of the smaller one.</summary>
    public static bool Overlap(Boundary first, Boundary second)
    {
        var latitude = (ReferenceLatitude(first) + ReferenceLatitude(second)) / 2;
        var a = ToPolygon(first, latitude);
        var b = ToPolygon(second, latitude);
        if (a is null || b is null || !a.EnvelopeInternal.Intersects(b.EnvelopeInternal))
        {
            return false;
        }

        var smaller = Math.Min(a.Area, b.Area);
        if (smaller <= 0)
        {
            return false;
        }

        try
        {
            // The robust overlay handles nearly collinear rings that the classic one can fail on.
            var common = OverlayNGRobust.Overlay(a, b, SpatialFunction.Intersection);
            return common.Area > OverlapShare * smaller;
        }
        catch (TopologyException)
        {
            // A boundary that cannot be compared is not marked; the field list must still work.
            return false;
        }
    }

    private static double ReferenceLatitude(Boundary boundary) =>
        boundary.Outer.Count == 0 ? 0 : boundary.Outer.Average(point => point.Latitude);

    /// <summary>The boundary as a valid polygon in metres, or null if it has too few points.</summary>
    private static Geometry? ToPolygon(Boundary boundary, double referenceLatitude)
    {
        var shell = ToRing(boundary.Outer, referenceLatitude);
        if (shell is null)
        {
            return null;
        }

        var holes = boundary.Holes.Select(hole => ToRing(hole, referenceLatitude)).OfType<LinearRing>().ToArray();
        var polygon = Factory.CreatePolygon(shell, holes);

        // Recorded boundaries can cross themselves; making them valid keeps area and intersection well defined.
        return polygon.IsValid ? polygon : NetTopologySuite.Geometries.Utilities.GeometryFixer.Fix(polygon);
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
