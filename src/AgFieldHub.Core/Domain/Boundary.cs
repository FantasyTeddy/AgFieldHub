namespace AgFieldHub.Core.Domain;

/// <summary>The boundary of a field: an outer ring and any number of holes.</summary>
public sealed record Boundary(IReadOnlyList<GeoPoint> Outer, IReadOnlyList<IReadOnlyList<GeoPoint>> Holes);
