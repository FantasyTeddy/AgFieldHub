using System.Buffers.Binary;
using AgFieldHub.Core.Ports;
using NetTopologySuite.Geometries;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>Reads the shapes of a <c>.shp</c> file, following ESRI's "Shapefile Technical Description" of July 1998.</summary>
internal static class ShapeTable
{
    /// <summary>The most points all shapes may have together; one without points counts as one.</summary>
    public const int MaximumPoints = 500_000;

    /// <summary>The most rings one shape may have; sorting out which is a hole compares each with all others.</summary>
    public const int MaximumRings = 1_000;

    private const int HeaderSize = 100;
    private const int NullShape = 0;

    // Polygons without and with heights (Z) and measures (M). Heights and measures follow the points and are not read.
    private static readonly int[] PolygonTypes = [5, 15, 25];

    /// <summary>The rings of each shape, in the coordinates of the file. A row without a shape has no rings.</summary>
    public static IReadOnlyList<IReadOnlyList<Coordinate[]>> Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize || BinaryPrimitives.ReadInt32BigEndian(data) != 9994)
        {
            throw Damaged();
        }

        if (!PolygonTypes.Contains(BinaryPrimitives.ReadInt32LittleEndian(data[32..])))
        {
            throw new ImportFileException(ImportProblem.NoAreas);
        }

        var shapes = new List<IReadOnlyList<Coordinate[]>>();
        var points = 0;
        var rest = data[HeaderSize..];
        while (rest.Length > 0)
        {
            if (rest.Length < 12)
            {
                throw Damaged();
            }

            // The length is given in units of two bytes, without the 8 bytes of the record's header.
            var length = 2L * BinaryPrimitives.ReadInt32BigEndian(rest[4..]);
            if (length < 4 || length > rest.Length - 8)
            {
                throw Damaged();
            }

            shapes.Add(ReadShape(rest.Slice(8, (int)length), ref points));
            rest = rest[(8 + (int)length)..];
        }

        return shapes;
    }

    private static List<Coordinate[]> ReadShape(ReadOnlySpan<byte> record, ref int points)
    {
        var type = BinaryPrimitives.ReadInt32LittleEndian(record);
        if (type == NullShape)
        {
            // Counts too: a small zip file can hold millions of them.
            Count(1, ref points);
            return [];
        }

        // Type, extent (4 numbers), number of rings, number of points, the start of each ring, the points.
        if (!PolygonTypes.Contains(type) || record.Length < 44)
        {
            throw Damaged();
        }

        var ringCount = BinaryPrimitives.ReadInt32LittleEndian(record[36..]);
        var pointCount = BinaryPrimitives.ReadInt32LittleEndian(record[40..]);
        if (ringCount < 0 || pointCount < 0 || 44 + (4L * ringCount) + (16L * pointCount) > record.Length)
        {
            throw Damaged();
        }

        Count(Math.Max(1, pointCount), ref points);
        if (ringCount > MaximumRings)
        {
            throw new ImportFileException(ImportProblem.TooLarge);
        }

        var rings = new List<Coordinate[]>(ringCount);
        var coordinates = record[(44 + (4 * ringCount))..];
        for (var i = 0; i < ringCount; i++)
        {
            var start = BinaryPrimitives.ReadInt32LittleEndian(record[(44 + (4 * i))..]);
            var end = i + 1 < ringCount ? BinaryPrimitives.ReadInt32LittleEndian(record[(48 + (4 * i))..]) : pointCount;
            if (start < 0 || end < start || end > pointCount)
            {
                throw Damaged();
            }

            var ring = new Coordinate[end - start];
            for (var j = 0; j < ring.Length; j++)
            {
                var offset = 16 * (start + j);
                ring[j] = new Coordinate(
                    BinaryPrimitives.ReadDoubleLittleEndian(coordinates[offset..]),
                    BinaryPrimitives.ReadDoubleLittleEndian(coordinates[(offset + 8)..]));
            }

            rings.Add(ring);
        }

        return rings;
    }

    private static void Count(int more, ref int points)
    {
        points += more;
        if (points > MaximumPoints)
        {
            throw new ImportFileException(ImportProblem.TooLarge);
        }
    }

    private static ImportFileException Damaged() => new(ImportProblem.NotReadable, "The .shp file is damaged.");
}
