using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>How an area of an imported file becomes a field (ADR-0039). Used by the import and when a state is rebuilt.</summary>
public static class ImportedField
{
    public const int MaximumNameLength = 100;

    // AgOpenGPS uses the name as the name of a folder.
    private static readonly char[] NotInNames = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>The state of the field: the name and the boundary. The origin is the middle of the boundary's extent.</summary>
    public static FieldState State(ImportArea area, string name)
    {
        ArgumentNullException.ThrowIfNull(area);
        var outer = area.Boundary.Outer;
        var origin = new GeoPoint(
            Middle(outer.Min(point => point.Latitude), outer.Max(point => point.Latitude)),
            Middle(outer.Min(point => point.Longitude), outer.Max(point => point.Longitude)));
        return new FieldState(name, origin, area.Boundary, []);
    }

    /// <summary>The name as it is stored, or null if nothing is left of it or it is too long.</summary>
    public static string? CleanName(string? name)
    {
        var clean = string.Concat((name ?? string.Empty)
                .Select(character => char.IsControl(character) || NotInNames.Contains(character) ? '-' : character))
            .Trim().TrimEnd('.', ' ');
        return clean.Length is 0 or > MaximumNameLength ? null : clean;
    }

    private static double Middle(double minimum, double maximum) => Math.Round((minimum + maximum) / 2, ImportArea.Decimals);
}
