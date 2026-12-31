using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>
/// Reads a file with the boundaries of any number of fields, for the import in the web interface (ADR-0039). Everything after
/// reading is the same for all formats.
/// </summary>
public interface IImportReader
{
    /// <summary>The format this reader handles, as stored with each original.</summary>
    string Format { get; }

    /// <summary>
    /// Reads the file. The result must stay the same for the same file: the states of imported fields are rebuilt from it.
    /// </summary>
    /// <exception cref="ImportFileException">The file as a whole cannot be used.</exception>
    ImportFile Read(ReadOnlyMemory<byte> data);
}

/// <summary>The content of a file to import.</summary>
/// <param name="Columns">The names of the columns of the file; empty if the format has none.</param>
/// <param name="Areas">What can become a field, in the order of the file.</param>
/// <param name="Faults">The rows that cannot be imported.</param>
/// <param name="Datum">
/// The name of the file's datum, such as "NAD83", if its positions can differ from those of a receiver by about 1 m or more.
/// </param>
public sealed record ImportFile(
    IReadOnlyList<string> Columns, IReadOnlyList<ImportArea> Areas, IReadOnlyList<ImportFault> Faults, string? Datum);

/// <summary>An area that can become a field.</summary>
/// <param name="Row">The row in the file, from 1.</param>
/// <param name="Part">Which of the separate parts of the row's shape this is, from 1.</param>
/// <param name="Parts">How many separate parts the shape has.</param>
/// <param name="Values">The row's value for each column, as text.</param>
/// <param name="Boundary">The boundary in WGS84.</param>
public sealed record ImportArea(int Row, int Part, int Parts, IReadOnlyList<string> Values, Boundary Boundary)
{
    /// <summary>The decimals of the coordinates in degrees that readers round to: 0.1 mm.</summary>
    public const int Decimals = 9;
}

/// <summary>A row that cannot be imported.</summary>
public sealed record ImportFault(int Row, ImportFaultKind Kind);

public enum ImportFaultKind
{
    /// <summary>The row has no shape, or one without an area.</summary>
    NoArea,

    /// <summary>The boundary crosses itself, or parts of the shape overlap.</summary>
    CrossesItself,

    /// <summary>The coordinates are not on the earth, so they do not fit the coordinate system of the file.</summary>
    OutsideWorld,
}

public enum ImportProblem
{
    /// <summary>The file is damaged, or not of a format that can be imported.</summary>
    NotReadable,

    /// <summary>A part of the file is missing; the detail names it.</summary>
    PartMissing,

    /// <summary>The zip file contains more than one file to import.</summary>
    SeveralFiles,

    /// <summary>The coordinate system is not supported; the detail names it.</summary>
    UnsupportedCoordinateSystem,

    /// <summary>The file contains points or lines, or nothing at all.</summary>
    NoAreas,

    /// <summary>The file is larger than an import may be.</summary>
    TooLarge,
}

/// <summary>A file that cannot be imported.</summary>
public sealed class ImportFileException(ImportProblem problem, string? detail = null, Exception? innerException = null)
    : Exception($"The file cannot be imported: {problem} {detail}".TrimEnd(), innerException)
{
    public ImportProblem Problem { get; } = problem;

    public string? Detail { get; } = detail;
}
