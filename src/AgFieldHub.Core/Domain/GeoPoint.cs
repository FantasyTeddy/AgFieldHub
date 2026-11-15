namespace AgFieldHub.Core.Domain;

/// <summary>A position in WGS84 degrees.</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude);
