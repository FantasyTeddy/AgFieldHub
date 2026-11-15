using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Tests;

/// <summary>Builds test geometry in metres around a point in a field, so that tests can speak in metres.</summary>
internal static class Geo
{
    private const double Latitude = 47.4;
    private const double Longitude = 8.5;
    private const double MetresPerDegree = Math.PI / 180 * 6_371_008.8;

    /// <summary>The point <paramref name="east"/> metres east and <paramref name="north"/> metres north of the reference.</summary>
    public static GeoPoint At(double east, double north) =>
        new(Latitude + north / MetresPerDegree, Longitude + east / (MetresPerDegree * Math.Cos(Latitude * Math.PI / 180)));

    /// <summary>A closed square ring with corners at (x, y) and (x + size, y + size), with one point every metre.</summary>
    public static List<GeoPoint> Square(double x, double y, double size)
    {
        var points = new List<GeoPoint>();
        for (var i = 0; i < size; i++)
        {
            points.Add(At(x + i, y));
        }

        for (var i = 0; i < size; i++)
        {
            points.Add(At(x + size, y + i));
        }

        for (var i = 0; i < size; i++)
        {
            points.Add(At(x + size - i, y + size));
        }

        for (var i = 0; i < size; i++)
        {
            points.Add(At(x, y + size - i));
        }

        points.Add(points[0]);
        return points;
    }
}
