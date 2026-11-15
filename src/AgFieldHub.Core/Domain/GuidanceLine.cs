namespace AgFieldHub.Core.Domain;

/// <summary>A guidance line of a field, identified by its name.</summary>
public sealed record GuidanceLine(string Name, GuidanceLineType Type, IReadOnlyList<GeoPoint> Points);

public enum GuidanceLineType
{
    /// <summary>A straight line through two points.</summary>
    AB,

    /// <summary>A curve through two or more points.</summary>
    Curve,
}
