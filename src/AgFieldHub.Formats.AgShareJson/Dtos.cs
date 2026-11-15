namespace AgFieldHub.Formats.AgShareJson;

// The JSON structures of the AgShare protocol, as described in docs/agopengps/agshare-protocol.md, section 4.
// Property names follow the protocol document; reading ignores capitalisation (API-10).

internal sealed record CoordinateDto(double Latitude, double Longitude);

internal sealed record PolygonDto(List<CoordinateDto>? Outer, List<List<CoordinateDto>>? Holes);

internal sealed record GuidanceTrackDto(string? Name, string? Type, List<CoordinateDto>? Coords);

internal sealed record UploadFieldDto(
    string? Name,
    bool? IsPublic,
    CoordinateDto? Origin,
    PolygonDto? Boundary,
    List<GuidanceTrackDto>? AbLines);

internal sealed record GetOwnFieldDto(
    Guid Id,
    string Name,
    double Latitude,
    double Longitude,
    DateTimeOffset CreatedAt,
    bool IsPublic);

internal sealed record GetFieldDto(
    Guid Id,
    string Name,
    bool IsPublic,
    DateTimeOffset CreatedAt,
    double Latitude,
    double Longitude,
    List<List<CoordinateDto>> Boundaries,
    List<GuidanceTrackDto> AbLines);
