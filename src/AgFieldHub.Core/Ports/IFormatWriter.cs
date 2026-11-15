using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Produces data of one format from the domain model (ADR-0006).</summary>
public interface IFormatWriter
{
    /// <summary>The format this writer produces.</summary>
    string Format { get; }

    byte[] WriteField(FieldSnapshot field);

    byte[] WriteFieldList(IReadOnlyList<FieldSummary> fields);
}

/// <summary>A field with the state of its current version.</summary>
public sealed record FieldSnapshot(Guid ExternalId, bool IsPublic, DateTimeOffset CreatedAt, FieldState State);

/// <summary>The values of a field that lists show.</summary>
public sealed record FieldSummary(Guid ExternalId, string Name, GeoPoint Origin, bool IsPublic, DateTimeOffset CreatedAt);
