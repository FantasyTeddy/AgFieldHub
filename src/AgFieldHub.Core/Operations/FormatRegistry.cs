using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>Finds the format reader or writer for a format name.</summary>
public sealed class FormatRegistry(IEnumerable<IFormatReader> readers, IEnumerable<IFormatWriter> writers)
{
    private readonly Dictionary<string, IFormatReader> _readers = readers.ToDictionary(reader => reader.Format);
    private readonly Dictionary<string, IFormatWriter> _writers = writers.ToDictionary(writer => writer.Format);

    public IFormatReader GetReader(string format) =>
        _readers.TryGetValue(format, out var reader) ? reader : throw new InvalidOperationException($"No reader for format \"{format}\".");

    public IFormatWriter GetWriter(string format) =>
        _writers.TryGetValue(format, out var writer) ? writer : throw new InvalidOperationException($"No writer for format \"{format}\".");
}
