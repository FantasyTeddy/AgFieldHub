using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Turns original data of one format into the domain model (ADR-0006).</summary>
public interface IFormatReader
{
    /// <summary>The format this reader handles, as stored with each original.</summary>
    string Format { get; }

    /// <summary>Reads the original data.</summary>
    /// <param name="data">The original data.</param>
    /// <param name="previous">
    /// The state the data applies to. Formats that describe only a change (for example a new boundary) apply it to this
    /// state. Formats that describe a complete field ignore it.
    /// </param>
    /// <exception cref="InvalidFieldDataException">The data cannot be read in this format.</exception>
    FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous);
}

/// <summary>The result of reading original data.</summary>
/// <param name="State">The field content.</param>
/// <param name="IsPublic">The public flag, if the format carries one.</param>
/// <param name="ChangedParts">
/// For data that describes only a change: the parts it changes (see <c>FieldParts</c>). Null for a complete field.
/// </param>
public sealed record FieldReading(FieldState State, bool? IsPublic, IReadOnlyCollection<string>? ChangedParts = null);

/// <summary>Original data that cannot be read in the expected format.</summary>
public sealed class InvalidFieldDataException(string message, Exception? innerException = null)
    : Exception(message, innerException);
