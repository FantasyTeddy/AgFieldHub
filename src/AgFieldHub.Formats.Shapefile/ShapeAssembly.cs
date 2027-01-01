using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.Operation.OverlayNG;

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

    /// <summary>Further from the origin than any point of the earth in any unit. Calculating with much larger numbers can fail.</summary>
    private const double LargestCoordinate = 1e9;

    private static readonly GeometryFactory Factory = new();

    /// <summary>The boundary of each separate part of the shape. There are none if the shape has a fault.</summary>
    public static IReadOnlyList<Boundary> ToBoundaries(
        IReadOnlyList<Coordinate[]> rings, CoordinateSystem coordinates, out ImportFaultKind? fault)
    {
        if (rings.Any(ring => ring.Any(point => !IsPossible(point.X) || !IsPossible(point.Y))))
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

    /// <summary>False also if it is not a number.</summary>
    private static bool IsPossible(double coordinate) => Math.Abs(coordinate) <= LargestCoordinate;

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
        var candidates = rings
            .Select(ring => (Ring: ring, Area: Area.OfRing(ring.CoordinateSequence), Inside: Factory.CreatePolygon(ring).InteriorPoint.Coordinate))
            .ToList();
        var around = candidates
            .Select(inner => candidates
                .Where(outer => inner.Area < outer.Area
                    && outer.Ring.EnvelopeInternal.Contains(inner.Ring.EnvelopeInternal)
                    // One point is enough, as rings that cross are refused later. Its own points do not tell: they can lie on the other
                    // ring, and with rounding a little outside.
                    && PointLocation.IsInRing(inner.Inside, outer.Ring.Coordinates))
                .OrderBy(outer => outer.Area)
                .Select(outer => outer.Ring)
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

    /// <summary>The polygons if they are valid, or repaired if that hardly changes the area; otherwise null.</summary>
    private static List<Polygon>? Repair(List<Polygon> polygons)
    {
        // First, as the other checks take very long for such input.
        if (FieldGeometry.IsTangled(polygons))
        {
            return null;
        }

        var repaired = new List<Polygon>();
        foreach (var polygon in polygons)
        {
            if (polygon.IsValid)
            {
                repaired.Add(polygon);
                continue;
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

        return repaired.Count == 1 || !Overlap(repaired) ? repaired : null;
    }

    /// <summary>Whether parts cover the same ground. They may share an edge: each becomes a field of its own.</summary>
    private static bool Overlap(List<Polygon> parts)
    {
        Geometry all = Factory.CreateMultiPolygon([.. parts]);
        return !all.IsValid && all.Area - OverlayNGRobust.Union(all).Area > LargestRepair * parts.Min(part => part.Area);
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
