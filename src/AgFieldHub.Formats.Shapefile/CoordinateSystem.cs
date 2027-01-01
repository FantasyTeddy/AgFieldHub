using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>
/// The coordinate system of a file, from its <c>.prj</c> file. Converts to latitude and longitude in the same datum: only datums
/// close to WGS84 are accepted, and no shift between datums is applied (ADR-0039).
/// </summary>
internal sealed class CoordinateSystem
{
    private const double Degree = Math.PI / 180;

    // Datums within about 2 m of WGS84, without prefix, punctuation and case, as programs write these differently.
    private static readonly string[] CloseDatums =
    [
        "wgs1984", "worldgeodeticsystem1984",
        "northamerican1983", "northamericandatum1983", "nad1983", "nad83",
        "etrs1989", "etrs89", "europeanterrestrialreferencesystem1989", "europeanterrestrialreferencesystem1989ensemble",
        "rgf1993", "rgf93", "reseaugeodesiquefrancais1993",
        // ETRS89 in Sweden, Finland and Ireland.
        "sweref99", "eureffin", "irenet95",
        "gda1994", "gda94", "geocentricdatumofaustralia1994", "gda2020", "geocentricdatumofaustralia2020",
        "nzgd2000", "newzealandgeodeticdatum2000",
        // Replaces NAD83 in the USA and Canada, and follows the global system.
        "natrf2022", "northamericanterrestrialreferenceframe2022",
        "sirgas2000", "sistemadereferenciageocentricoparalasamericas2000", "itrf",
    ];

    // Datums that move with their continent. Those of CloseDatums that are missing here differ by less.
    private static readonly (string Name, string[] Spellings)[] NotedDatums =
    [
        ("NAD83", ["northamerican1983", "northamericandatum1983", "nad1983", "nad83"]),
        ("GDA94", ["gda1994", "gda94", "geocentricdatumofaustralia1994"]),
        ("NZGD2000", ["nzgd2000", "newzealandgeodeticdatum2000"]),
        ("ETRS89", ["etrs1989", "etrs89", "europeanterrestrialreferencesystem1989", "rgf1993", "rgf93", "reseaugeodesiquefrancais1993",
            "sweref99", "eureffin", "irenet95"]),
    ];

    // A parameter with another name could mean any of these. Leaving it out would put the fields in a wrong place.
    private static readonly HashSet<string> KnownParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "false_easting", "false_northing", "central_meridian", "longitude_of_center", "latitude_of_origin", "latitude_of_center",
        "scale_factor", "standard_parallel_1", "standard_parallel_2",
        // Says which sphere Web Mercator uses, which its name says already.
        "auxiliary_sphere_type",
    };

    private readonly Func<double, double, GeoPoint> _toGeographic;

    private CoordinateSystem(string datum, Func<double, double, GeoPoint> toGeographic)
    {
        _toGeographic = toGeographic;
        NotedDatum = NotedDatums.FirstOrDefault(noted => noted.Spellings.Any(spelling => datum.StartsWith(spelling, StringComparison.Ordinal))).Name;
    }

    /// <summary>The datum, if its positions differ from today's WGS84 by about 1 m or more.</summary>
    public string? NotedDatum { get; }

    public GeoPoint ToGeographic(double x, double y) => _toGeographic(x, y);

    /// <exception cref="ImportFileException">The coordinate system is not supported, or the text cannot be read.</exception>
    public static CoordinateSystem Read(string text)
    {
        WktNode root;
        try
        {
            root = WktNode.Parse(text);
        }
        catch (FormatException exception)
        {
            throw new ImportFileException(ImportProblem.NotReadable, "The .prj file cannot be read.", exception);
        }

        var name = root.Values.Count > 0 ? root.Values[0] as string : null;
        try
        {
            return Create(root) ?? throw new ImportFileException(ImportProblem.UnsupportedCoordinateSystem, name);
        }
        catch (FormatException exception)
        {
            throw new ImportFileException(ImportProblem.UnsupportedCoordinateSystem, name, exception);
        }
    }

    private static CoordinateSystem? Create(WktNode root)
    {
        var isGeographic = root.Keyword.Equals("GEOGCS", StringComparison.OrdinalIgnoreCase);
        var geographic = isGeographic ? root : root.Find("GEOGCS");
        if (geographic?.Find("DATUM") is not { } datumNode
            || datumNode.Find("SPHEROID") is not { } spheroid
            || IsCloseToWgs84(datumNode.Text(0)) is not { } datum
            || (geographic.Find("PRIMEM") is { } meridian && meridian.Number(1) != 0)
            || (geographic.Find("UNIT") is { } angle && Math.Abs(angle.Number(1) - Degree) > 1e-9)
            || spheroid.Number(1) <= 0
            || spheroid.Number(2) <= 1)
        {
            return null;
        }

        if (isGeographic)
        {
            return new CoordinateSystem(datum, (x, y) => new GeoPoint(y, x));
        }

        if (!root.Keyword.Equals("PROJCS", StringComparison.OrdinalIgnoreCase) || root.Find("PROJECTION") is not { } projection)
        {
            return null;
        }

        var parameters = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in root.FindAll("PARAMETER"))
        {
            parameters[node.Text(0)] = node.Number(1);
        }

        var unit = root.Find("UNIT")?.Number(1) ?? 1;
        if (!parameters.Keys.All(KnownParameters.Contains)
            || !(parameters.ContainsKey("central_meridian") || parameters.ContainsKey("longitude_of_center"))
            || unit <= 0)
        {
            return null;
        }

        // Parameters have two names, one for each family of programs.
        double Value(string parameter, string alternative, double missing) =>
            parameters.TryGetValue(parameter, out var value) || parameters.TryGetValue(alternative, out value) ? value : missing;

        var shape = new Ellipsoid(spheroid.Number(1), 1 / spheroid.Number(2));
        var origin = Value("latitude_of_origin", "latitude_of_center", 0) * Degree;
        var central = Value("central_meridian", "longitude_of_center", 0) * Degree;
        var scale = Value("scale_factor", "scale_factor", 1);
        var firstParallel = Value("standard_parallel_1", "standard_parallel_1", origin / Degree) * Degree;
        var secondParallel = Value("standard_parallel_2", "standard_parallel_2", firstParallel / Degree) * Degree;
        Func<double, double, GeoPoint>? inverse = projection.Text(0).ToUpperInvariant() switch
        {
            "TRANSVERSE_MERCATOR" or "GAUSS_KRUGER" => Projections.TransverseMercator(shape, scale, origin, central),
            "LAMBERT_CONFORMAL_CONIC" or "LAMBERT_CONFORMAL_CONIC_1SP" or "LAMBERT_CONFORMAL_CONIC_2SP" =>
                Projections.Lambert(shape, scale, origin, firstParallel, secondParallel, central),
            "ALBERS" or "ALBERS_CONIC_EQUAL_AREA" => Projections.Albers(shape, origin, firstParallel, secondParallel, central),
            "MERCATOR_AUXILIARY_SPHERE" when firstParallel == 0 => Projections.WebMercator(shape, central),
            _ => null,
        };
        if (inverse is null)
        {
            return null;
        }

        var east = Value("false_easting", "false_easting", 0);
        var north = Value("false_northing", "false_northing", 0);
        return new CoordinateSystem(datum, (x, y) => inverse((x - east) * unit, (y - north) * unit));
    }

    /// <summary>The simplified name of a datum that is close to WGS84; otherwise null.</summary>
    private static string? IsCloseToWgs84(string datum)
    {
        var name = datum.StartsWith("D_", StringComparison.OrdinalIgnoreCase) ? datum[2..] : datum;
        var simple = new string([.. name.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant)]);

        // Later realisations have a suffix, such as "NAD_1983_2011", "WGS_1984_(G1762)" and "ITRF_2014".
        return CloseDatums.Any(close => simple.StartsWith(close, StringComparison.Ordinal)) ? simple : null;
    }
}
