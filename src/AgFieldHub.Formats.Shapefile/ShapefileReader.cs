using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>Reads a shapefile in a zip file: each separate part of a shape becomes an area (ADR-0039, IO-09).</summary>
public sealed class ShapefileReader : IImportReader
{
    public string Format => FormatNames.Shapefile;

    public ImportFile Read(ReadOnlyMemory<byte> data)
    {
        var archive = ShapefileArchive.Open(data);
        var coordinates = CoordinateSystem.Read(archive.Projection);
        var shapes = ShapeTable.Read(archive.Shapes);
        var table = AttributeTable.Read(archive.Attributes, archive.CodePage);
        if (table.Rows.Count != shapes.Count)
        {
            throw new ImportFileException(ImportProblem.NotReadable, "The numbers of shapes and rows differ.");
        }

        var areas = new List<ImportArea>();
        var faults = new List<ImportFault>();
        for (var i = 0; i < shapes.Count; i++)
        {
            if (table.Rows[i] is not { } values)
            {
                // A deleted row stays in the file until a program tidies it up.
                continue;
            }

            var boundaries = ShapeAssembly.ToBoundaries(shapes[i], coordinates, out var fault);
            if (fault is { } kind)
            {
                faults.Add(new ImportFault(i + 1, kind));
            }

            areas.AddRange(boundaries.Select((boundary, part) => new ImportArea(i + 1, part + 1, boundaries.Count, values, boundary)));
        }

        return areas.Count == 0 && faults.Count == 0
            ? throw new ImportFileException(ImportProblem.NoAreas)
            : new ImportFile(table.Columns, areas, faults, coordinates.NotedDatum);
    }
}
