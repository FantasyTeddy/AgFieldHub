namespace AgFieldHub.Core.Domain;

/// <summary>
/// The complete content of a field after a version: the domain model snapshot that is derived from the
/// original data and stored with the version (ADR-0015).
/// </summary>
public sealed record FieldState(string Name, GeoPoint Origin, Boundary? Boundary, IReadOnlyList<GuidanceLine> GuidanceLines);
