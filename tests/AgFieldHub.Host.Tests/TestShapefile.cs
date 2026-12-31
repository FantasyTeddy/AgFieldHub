using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace AgFieldHub.Host.Tests;

/// <summary>Writes small shapefiles with squares in WGS84, whose table has the columns FARM and NUMBER.</summary>
internal static class TestShapefile
{
    private const double MetresPerDegree = 111_320;

    private const string Wgs84 =
        """GEOGCS["GCS_WGS_1984",DATUM["D_WGS_1984",SPHEROID["WGS_1984",6378137.0,298.257223563]],PRIMEM["Greenwich",0.0],UNIT["Degree",0.0174532925199433]]""";

    /// <summary>A square whose south-west corner is some metres east of the one of <see cref="AgShareUploads.Field"/>.</summary>
    public readonly record struct Square(double East, double Side);

    public sealed record Row(string Farm, string Number, params Square[] Parts);

    public static byte[] Create(params Row[] rows)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "fields.shp", Shapes(rows));
            Add(zip, "fields.dbf", Table(rows));
            Add(zip, "fields.prj", Encoding.ASCII.GetBytes(Wgs84));
        }

        return file.ToArray();
    }

    private static void Add(ZipArchive zip, string name, byte[] content)
    {
        using var entry = zip.CreateEntry(name).Open();
        entry.Write(content);
    }

    private static byte[] Shapes(Row[] rows)
    {
        using var data = new MemoryStream();
        data.Write(new byte[100]);
        for (var i = 0; i < rows.Length; i++)
        {
            using var shape = new MemoryStream();
            using var writer = new BinaryWriter(shape);
            writer.Write(5);
            writer.Write(new byte[32]);
            writer.Write(rows[i].Parts.Length);
            writer.Write(rows[i].Parts.Length * 5);
            for (var part = 0; part < rows[i].Parts.Length; part++)
            {
                writer.Write(part * 5);
            }

            foreach (var (east, side) in rows[i].Parts)
            {
                const double metres = MetresPerDegree * 0.68199836006249848; // the cosine of 47°
                var (west, south) = (8 + (east / metres), 47d);
                var (right, north) = (8 + ((east + side) / metres), 47 + (side / MetresPerDegree));
                foreach (var (x, y) in new[] { (west, south), (west, north), (right, north), (right, south), (west, south) })
                {
                    writer.Write(x);
                    writer.Write(y);
                }
            }

            var header = new byte[8];
            BinaryPrimitives.WriteInt32BigEndian(header, i + 1);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), (int)shape.Length / 2);
            data.Write(header);
            data.Write(shape.ToArray());
        }

        var file = data.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(file, 9994);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(24), file.Length / 2);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(28), 1000);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(32), 5);
        return file;
    }

    private static byte[] Table(Row[] rows)
    {
        const int width = 20;
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write([3, 126, 1, 1]);
        writer.Write(rows.Length);
        writer.Write((short)(32 + (2 * 32) + 1));
        writer.Write((short)(1 + (2 * width)));
        writer.Write(new byte[20]);
        foreach (var column in new[] { "FARM", "NUMBER" })
        {
            writer.Write(Encoding.ASCII.GetBytes(column.PadRight(11, '\0')));
            writer.Write('C');
            writer.Write(0);
            writer.Write((byte)width);
            writer.Write(new byte[15]);
        }

        writer.Write((byte)13);
        foreach (var row in rows)
        {
            writer.Write(Encoding.ASCII.GetBytes($" {row.Farm,-width}{row.Number,-width}"));
        }

        writer.Write((byte)26);
        writer.Flush();
        return data.ToArray();
    }
}
