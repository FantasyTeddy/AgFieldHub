using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>Makes boundaries of the rings of a shape.</summary>
/// <remarks>
/// The format tells outer rings and holes apart by their direction, and programs do not keep to it. What counts here is only which
/// ring lies inside which: a ring inside an outer ring is a hole, a ring inside a hole is an area again.
/// </remarks>
internal static class ShapeAssembly
{
    /// <summary>
    /// The share of the area that a repair may change. Repairing removes tiny loops and rings that touch themselves. It must not
    /// guess what a boundary that really crosses itself was meant to be.
    /// </summary>
    private const double LargestRepair = 0.001;

    private static readonly GeometryFactory Factory = new();

    /// <summary>The boundary of each separate part of the shape. There are none if the shape has a fault.</summary>
    public static IReadOnlyList<Boundary> ToBoundaries(
        IReadOnlyList<Coordinate[]> rings, CoordinateSystem coordinates, out ImportFaultKind? fault)
    {
        if (rings.Any(ring => ring.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y))))
        {
            fault = ImportFaultKind.OutsideWorld;
            return [];
        }

        var polygons = Assemble([.. rings.Select(ToRing).OfType<LinearRing>().Where(EnclosesArea)]);
        if (polygons.Count == 0)
        {
            fault = ImportFaultKind.NoArea;
            return [];
        }

        if (Repair(polygons) is not { } valid)
        {
            fault = ImportFaultKind.CrossesItself;
            return [];
        }

        var boundaries = new List<Boundary>();
        foreach (var polygon in valid)
        {
            if (ToPoints(polygon.Shell, coordinates) is not { } outer
                || polygon.Holes.Select(hole => ToPoints(hole, coordinates)).ToList() is not { } holes
                || holes.Contains(null))
            {
                fault = ImportFaultKind.OutsideWorld;
                return [];
            }

            boundaries.Add(new Boundary(outer, holes!));
        }

        fault = null;
        return boundaries;
    }

    /// <summary>A closed ring without repeated points, or null if too few points are left.</summary>
    private static LinearRing? ToRing(Coordinate[] points)
    {
        var distinct = new List<Coordinate>(points.Length + 1);
        foreach (var point in points)
        {
            if (distinct.Count == 0 || !distinct[^1].Equals2D(point))
            {
                distinct.Add(point);
            }
        }

        if (distinct.Count > 0 && !distinct[0].Equals2D(distinct[^1]))
        {
            distinct.Add(distinct[0]);
        }

        return distinct.Count < 4 ? null : Factory.CreateLinearRing([.. distinct]);
    }

    /// <summary>
    /// Whether the points are not all on one line. The area cannot tell: the two halves of a figure eight cancel each other out, and
    /// such a ring must be reported and not left out.
    /// </summary>
    private static bool EnclosesArea(LinearRing ring) => ring.ConvexHull() is Polygon;

    private static List<Polygon> Assemble(IReadOnlyList<LinearRing> rings)
    {
        // The rings around each ring, the smallest first.
        var around = rings
            .Select(ring => rings
                .Where(other => !ReferenceEquals(ring, other) && IsInside(ring, other))
                .OrderBy(other => Area.OfRing(other.CoordinateSequence))
                .ToList())
            .ToList();
        var polygons = new List<Polygon>();
        for (var i = 0; i < rings.Count; i++)
        {
            if (around[i].Count % 2 == 0)
            {
                var holes = rings.Where((_, j) => around[j].Count % 2 == 1 && ReferenceEquals(around[j][0], rings[i]));
                polygons.Add(Factory.CreatePolygon(rings[i], [.. holes]));
            }
        }

        return polygons;
    }

    /// <summary>Whether a ring lies inside another. Rings may touch, so the first point that is not on the other decides.</summary>
    private static bool IsInside(LinearRing ring, LinearRing other)
    {
        if (!other.EnvelopeInternal.Contains(ring.EnvelopeInternal))
        {
            return false;
        }

        foreach (var point in ring.Coordinates)
        {
            var location = PointLocation.LocateInRing(point, other.Coordinates);
            if (location != Location.Boundary)
            {
                return location == Location.Interior;
            }
        }

        return false;
    }

    /// <summary>The polygons if they are valid, or repaired if that hardly changes the area; otherwise null.</summary>
    private static List<Polygon>? Repair(List<Polygon> polygons)
    {
        var repaired = new List<Polygon>();
        foreach (var polygon in polygons)
        {
            if (polygon.IsValid)
            {
                repaired.Add(polygon);
                continue;
            }

            if (FieldGeometry.IsTangled(polygon))
            {
                return null;
            }

            var before = polygon.Area;
            var fixedParts = PolygonExtracter.GetPolygons(GeometryFixer.Fix(polygon)).Cast<Polygon>()
                .Where(part => part.Area > LargestRepair * before)
                .OrderBy(part => part.EnvelopeInternal.MinX).ThenBy(part => part.EnvelopeInternal.MinY).ThenBy(part => part.Area)
                .ToList();
            if (Math.Abs(fixedParts.Sum(part => part.Area) - before) > LargestRepair * before)
            {
                return null;
            }

            repaired.AddRange(fixedParts);
        }

        return repaired.Count == 1 || Factory.CreateMultiPolygon([.. repaired]).IsValid ? repaired : null;
    }

    /// <summary>The points of a ring in WGS84, without repeating the first at the end, or null if one is not on the earth.</summary>
    private static List<GeoPoint>? ToPoints(LineString ring, CoordinateSystem coordinates)
    {
        var points = ring.Coordinates.SkipLast(1).Select(point => coordinates.ToGeographic(point.X, point.Y)).ToList();
        return points.All(point => Math.Abs(point.Latitude) <= 90 && Math.Abs(point.Longitude) <= 180)
            ? [.. points.Select(point => new GeoPoint(
                Math.Round(point.Latitude, ImportArea.Decimals), Math.Round(point.Longitude, ImportArea.Decimals)))]
            : null;
    }
}
