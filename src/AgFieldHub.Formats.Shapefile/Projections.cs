using AgFieldHub.Core.Domain;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>The shape of the earth of a datum.</summary>
/// <param name="Axis">The equatorial radius in metres.</param>
/// <param name="Flattening">The flattening.</param>
internal readonly record struct Ellipsoid(double Axis, double Flattening)
{
    /// <summary>The first eccentricity.</summary>
    public double Eccentricity => Math.Sqrt(Flattening * (2 - Flattening));
}

/// <summary>
/// The way back from the metres of a map projection to latitude and longitude. All angles are in radians. The formulas are those of
/// J. P. Snyder, "Map Projections: A Working Manual" (USGS, 1987); for Transverse Mercator, the series of Krüger in the form of
/// C. F. F. Karney, "Transverse Mercator with an accuracy of a few nanometers" (2011).
/// </summary>
internal static class Projections
{
    private const int Iterations = 8;

    public static Func<double, double, GeoPoint> WebMercator(Ellipsoid shape, double central) =>
        (x, y) => ToPoint(Math.Atan(Math.Sinh(y / shape.Axis)), central + (x / shape.Axis));

    public static Func<double, double, GeoPoint> TransverseMercator(Ellipsoid shape, double scale, double origin, double central)
    {
        var e = shape.Eccentricity;
        var n = shape.Flattening / (2 - shape.Flattening);
        var n2 = n * n;
        var n3 = n2 * n;
        var n4 = n3 * n;
        var radius = scale * shape.Axis / (1 + n) * (1 + (n2 / 4) + (n4 / 64));
        double[] alpha =
        [
            (n / 2) - (2 * n2 / 3) + (5 * n3 / 16) + (41 * n4 / 180),
            (13 * n2 / 48) - (3 * n3 / 5) + (557 * n4 / 1440),
            (61 * n3 / 240) - (103 * n4 / 140),
            49561 * n4 / 161280,
        ];
        double[] beta =
        [
            (n / 2) - (2 * n2 / 3) + (37 * n3 / 96) - (n4 / 360),
            (n2 / 48) + (n3 / 15) - (437 * n4 / 1440),
            (17 * n3 / 480) - (37 * n4 / 840),
            4397 * n4 / 161280,
        ];

        var originConformal = Math.Atan(ConformalTangent(origin, e));
        var originNorth = originConformal;
        for (var j = 0; j < alpha.Length; j++)
        {
            originNorth += alpha[j] * Math.Sin(2 * (j + 1) * originConformal);
        }

        return (x, y) =>
        {
            var xi = (y / radius) + originNorth;
            var eta = x / radius;
            var (north, east) = (xi, eta);
            for (var j = 0; j < beta.Length; j++)
            {
                var k = 2 * (j + 1);
                north -= beta[j] * Math.Sin(k * xi) * Math.Cosh(k * eta);
                east -= beta[j] * Math.Cos(k * xi) * Math.Sinh(k * eta);
            }

            var sinh = Math.Sinh(east);
            var cos = Math.Cos(north);
            return ToPoint(FromConformalTangent(Math.Sin(north) / Math.Sqrt((sinh * sinh) + (cos * cos)), e), central + Math.Atan2(sinh, cos));
        };
    }

    public static Func<double, double, GeoPoint> Lambert(
        Ellipsoid shape, double scale, double origin, double firstParallel, double secondParallel, double central)
    {
        var e = shape.Eccentricity;
        double T(double latitude) => Math.Exp(-Math.Asinh(ConformalTangent(latitude, e)));
        double M(double latitude) => ParallelRadius(latitude, e);

        var n = Math.Abs(firstParallel - secondParallel) < 1e-12
            ? Math.Sin(firstParallel)
            : Math.Log(M(firstParallel) / M(secondParallel)) / Math.Log(T(firstParallel) / T(secondParallel));
        var size = shape.Axis * scale * M(firstParallel) / (n * Math.Pow(T(firstParallel), n));
        var originRadius = size * Math.Pow(T(origin), n);
        return (x, y) =>
        {
            var (radius, angle) = ToPolar(x, originRadius - y, n);
            var t = Math.Pow(radius / size, 1 / n);
            return ToPoint(FromConformalTangent(Math.Sinh(-Math.Log(t)), e), central + (angle / n));
        };
    }

    public static Func<double, double, GeoPoint> Albers(
        Ellipsoid shape, double origin, double firstParallel, double secondParallel, double central)
    {
        var e = shape.Eccentricity;
        double Q(double latitude)
        {
            var s = e * Math.Sin(latitude);
            return (1 - (e * e)) * ((Math.Sin(latitude) / (1 - (s * s))) + (Math.Atanh(s) / e));
        }

        double M(double latitude) => ParallelRadius(latitude, e);

        var m = M(firstParallel);
        var n = Math.Abs(firstParallel - secondParallel) < 1e-12
            ? Math.Sin(firstParallel)
            : ((m * m) - (M(secondParallel) * M(secondParallel))) / (Q(secondParallel) - Q(firstParallel));
        var c = (m * m) + (n * Q(firstParallel));
        var originRadius = shape.Axis * Math.Sqrt(c - (n * Q(origin))) / n;
        return (x, y) =>
        {
            var (radius, angle) = ToPolar(x, originRadius - y, n);
            var q = (c - Math.Pow(radius * n / shape.Axis, 2)) / n;
            var latitude = Math.Asin(q / 2);
            for (var i = 0; i < Iterations; i++)
            {
                var s = e * Math.Sin(latitude);
                var slope = 2 * (1 - (e * e)) * Math.Cos(latitude) / Math.Pow(1 - (s * s), 2);
                latitude += (q - Q(latitude)) / slope;
            }

            return ToPoint(latitude, central + (angle / n));
        };
    }

    /// <summary>The distance from the tip of a cone, and the angle around it. South of the equator, the cone points down.</summary>
    private static (double Radius, double Angle) ToPolar(double x, double y, double n) =>
        (Math.Sign(n) * Math.Sqrt((x * x) + (y * y)), Math.Atan2(Math.Sign(n) * x, Math.Sign(n) * y));

    /// <summary>The radius of a circle of latitude, for an equatorial radius of 1.</summary>
    private static double ParallelRadius(double latitude, double e)
    {
        var s = e * Math.Sin(latitude);
        return Math.Cos(latitude) / Math.Sqrt(1 - (s * s));
    }

    /// <summary>The tangent of the conformal latitude.</summary>
    private static double ConformalTangent(double latitude, double e)
    {
        var tangent = Math.Tan(latitude);
        var s = Math.Sinh(e * Math.Atanh(e * Math.Sin(latitude)));
        return (tangent * Math.Sqrt(1 + (s * s))) - (s * Math.Sqrt(1 + (tangent * tangent)));
    }

    /// <summary>The latitude for the tangent of a conformal latitude, by Newton's method.</summary>
    private static double FromConformalTangent(double conformal, double e)
    {
        var t = conformal;
        for (var i = 0; i < Iterations; i++)
        {
            var root = Math.Sqrt(1 + (t * t));
            var s = Math.Sinh(e * Math.Atanh(e * t / root));
            var current = (t * Math.Sqrt(1 + (s * s))) - (s * root);
            t += (conformal - current) / Math.Sqrt(1 + (current * current))
                * (1 + ((1 - (e * e)) * t * t)) / ((1 - (e * e)) * root);
        }

        return Math.Atan(t);
    }

    private static GeoPoint ToPoint(double latitude, double longitude)
    {
        var degrees = longitude * 180 / Math.PI;
        return new GeoPoint(latitude * 180 / Math.PI, degrees > 180 ? degrees - 360 : degrees < -180 ? degrees + 360 : degrees);
    }
}
