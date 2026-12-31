using System.IO.Compression;
using System.Text;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>The files of a shapefile in a zip file.</summary>
internal sealed record ShapefileArchive(byte[] Shapes, byte[] Attributes, string Projection, string? CodePage)
{
    /// <summary>
    /// The largest size of the unpacked files together, in bytes. A small zip file can contain far more than fits into memory.
    /// </summary>
    public const int MaximumSize = 50_000_000;

    private const int MaximumTextSize = 20_000;

    public static ShapefileArchive Open(ReadOnlyMemory<byte> data)
    {
        try
        {
            using var stream = new MemoryStream(data.ToArray(), writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

            // macOS adds a hidden twin of each file.
            var files = zip.Entries
                .Where(entry => entry.Name.Length > 0 && !entry.Name.StartsWith("._", StringComparison.Ordinal))
                .ToList();
            var shapes = files.Where(entry => HasExtension(entry, ".shp")).ToList();
            var shape = shapes.Count switch
            {
                0 => throw new ImportFileException(ImportProblem.PartMissing, ".shp"),
                1 => shapes[0],
                _ => throw new ImportFileException(ImportProblem.SeveralFiles),
            };

            var remaining = MaximumSize;
            var attributes = Find(".dbf") ?? throw new ImportFileException(ImportProblem.PartMissing, ".dbf");
            var projection = Find(".prj") ?? throw new ImportFileException(ImportProblem.PartMissing, ".prj");
            return new ShapefileArchive(
                Unpack(shape, ref remaining),
                Unpack(attributes, ref remaining),
                UnpackText(projection),
                Find(".cpg") is { } codePage ? UnpackText(codePage) : null);

            ZipArchiveEntry? Find(string extension)
            {
                var name = Path.ChangeExtension(shape.FullName, extension);
                return files.Find(entry => string.Equals(entry.FullName, name, StringComparison.OrdinalIgnoreCase));
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException)
        {
            throw new ImportFileException(ImportProblem.NotReadable, "The zip file cannot be read.", exception);
        }
    }

    private static bool HasExtension(ZipArchiveEntry entry, string extension) =>
        entry.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    private static string UnpackText(ZipArchiveEntry entry)
    {
        var remaining = MaximumTextSize;
        return Encoding.UTF8.GetString(Unpack(entry, ref remaining)).TrimStart('\uFEFF');
    }

    /// <summary>Unpacks an entry. The size it claims may be wrong, so what is unpacked is counted.</summary>
    private static byte[] Unpack(ZipArchiveEntry entry, ref int remaining)
    {
        using var source = entry.Open();
        using var target = new MemoryStream();
        var buffer = new byte[81_920];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            remaining -= read;
            if (remaining < 0)
            {
                throw new ImportFileException(ImportProblem.TooLarge);
            }

            target.Write(buffer, 0, read);
        }

        return target.ToArray();
    }
}
