using System.IO.Compression;
using System.Text.Json;
using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.Shapefile.Tests;

/// <summary>Files made with other tools (<c>Files/make.py</c>), so that reading is checked independently.</summary>
public class ShapefileReaderTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Files");

    private static readonly Dictionary<string, double[][]> Expected =
        JsonSerializer.Deserialize<Dictionary<string, double[][]>>(File.ReadAllText(Path.Combine(Folder, "expected.json")))!;

    public static TheoryData<string> CoordinateSystems => new(Expected.Keys);

    [Theory]
    [MemberData(nameof(CoordinateSystems))]
    public void Positions_are_within_a_tenth_of_a_millimetre(string name)
    {
        var points = Assert.Single(Read($"crs_{name}").Areas).Boundary.Outer;

        Assert.Equal(Expected[name].Length, points.Count);
        for (var i = 0; i < points.Count; i++)
        {
            Assert.InRange(Distance(points[i], new GeoPoint(Expected[name][i][1], Expected[name][i][0])), 0, 0.0001);
        }
    }

    [Theory]
    [InlineData("wgs84", null)]
    [InlineData("gda2020", null)]
    [InlineData("webmerc", null)]
    [InlineData("nad83", "NAD83")]
    [InlineData("utm15_gdal", "NAD83")]
    [InlineData("iowa_n_ft", "NAD83")]
    [InlineData("vicgrid", "GDA94")]
    [InlineData("utm32_etrs", "ETRS89")]
    [InlineData("lambert93", "ETRS89")]
    public void The_datum_is_named_if_it_differs_by_a_metre(string name, string? datum) =>
        Assert.Equal(datum, Read($"crs_{name}").Datum);

    /// <summary>The successor of NAD83. No program we have writes it yet, so the spelling is an assumption.</summary>
    [Theory]
    [InlineData("D_NATRF2022")]
    [InlineData("D_North_American_Terrestrial_Reference_Frame_2022")]
    public void The_successor_of_NAD83_is_not_taken_for_it(string datum) =>
        Assert.Null(CoordinateSystem.Read($"GEOGCS[\"a\",DATUM[\"{datum}\",SPHEROID[\"GRS_1980\",6378137.0,298.257222101]],PRIMEM[\"Greenwich\",0.0],UNIT[\"Degree\",0.0174532925199433]]").NotedDatum);

    [Theory]
    [InlineData("swiss")]
    [InlineData("gk3_dhdn")]
    [InlineData("rd_nl")]
    [InlineData("bng")]
    [InlineData("nad27")]
    public void Other_coordinate_systems_are_refused_by_name(string name)
    {
        var exception = AssertRefused(ImportProblem.UnsupportedCoordinateSystem, LoadFile($"crs_{name}"));
        Assert.False(string.IsNullOrEmpty(exception.Detail));
    }

    [Theory]
    [InlineData("shapes")]
    [InlineData("shapes_utf8_unnamed")]
    [InlineData("shapes_1252")]
    [InlineData("shapes_latin1")]
    public void Awkward_shapes_and_texts_are_read(string file)
    {
        var import = Read(file);

        Assert.Equal(["FARMNBR", "TRACTNBR", "CLUNBR", "CALCACRES", "UPDATED", "HEL", "NOTE"], import.Columns);
        Assert.Equal(["00120", "1000", "0", "39.5", "2026-05-01", "T", "simple"], import.Areas[0].Values);
        Assert.Equal(string.Empty, Area(import, "hole").Values[2]);
        Assert.Equal(11, Area(import, "Müller Ñandú").Row);

        Assert.Single(Area(import, "hole").Boundary.Holes);
        Assert.Single(Area(import, "hole first").Boundary.Holes);
        Assert.Empty(Area(import, "wrong direction").Boundary.Holes);
        Assert.Equal(4, Area(import, "double points").Boundary.Outer.Count);
        Assert.Equal([(1, 2, 0), (2, 2, 0)], Parts(import, "two parts"));
        Assert.Equal([(1, 2, 1), (2, 2, 0)], Parts(import, "island in hole"));
        Assert.DoesNotContain(import.Areas, area => area.Values[6] == "deleted");
        Assert.Equal(16.0, FieldGeometry.Area(Area(import, "simple").Boundary) / 10_000, 0.1);
        Assert.Equal(12.0, import.Areas.Where(area => area.Values[6] == "touches itself").Sum(area => FieldGeometry.Area(area.Boundary)) / 10_000, 0.1);
        Assert.Equal(
            [
                new ImportFault(6, ImportFaultKind.NoArea),
                new ImportFault(8, ImportFaultKind.CrossesItself),
                new ImportFault(14, ImportFaultKind.CrossesItself),
                new ImportFault(15, ImportFaultKind.NoArea),
            ],
            import.Faults);
    }

    [Fact]
    public void Heights_are_ignored() => Assert.Equal(4, Assert.Single(Read("heights").Areas).Boundary.Outer.Count);

    [Fact]
    public void Points_are_no_areas() => AssertRefused(ImportProblem.NoAreas, LoadFile("points"));

    [Theory]
    [InlineData(".shp")]
    [InlineData(".dbf")]
    [InlineData(".prj")]
    public void A_missing_part_is_named(string extension)
    {
        var data = Repack("shapes", files => files.Where(file => !file.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(extension, AssertRefused(ImportProblem.PartMissing, data).Detail);
    }

    [Fact]
    public void Several_shapefiles_are_refused() =>
        AssertRefused(
            ImportProblem.SeveralFiles,
            Repack("shapes", files => files.Concat(files.Select(file => (Name: "other/" + file.Name, file.Content)))));

    [Fact]
    public void Coordinates_that_do_not_fit_the_coordinate_system_are_reported()
    {
        var geographic = Repack("crs_wgs84", files => files);
        using var zip = new ZipArchive(new MemoryStream(geographic));
        var projection = Bytes(zip.GetEntry("field.prj")!);
        var import = new ShapefileReader().Read(Repack(
            "crs_utm15", files => files.Select(file => file.Name.EndsWith(".prj", StringComparison.Ordinal) ? (file.Name, projection) : file)));
        Assert.Empty(import.Areas);
        Assert.Equal([new ImportFault(1, ImportFaultKind.OutsideWorld)], import.Faults);
    }

    [Fact]
    public void Too_much_content_is_refused_whatever_the_zip_file_claims() =>
        AssertRefused(ImportProblem.TooLarge, Repack("shapes", files => files.Select(file =>
            file.Name.EndsWith(".dbf", StringComparison.Ordinal) ? (file.Name, new byte[ShapefileArchive.MaximumSize]) : file)));

    /// <summary>A few kilobytes can claim very many rows and columns, which would fill the memory of the server.</summary>
    [Theory]
    [InlineData(100_000, 0, 1, ImportProblem.NotReadable)]
    [InlineData(1, 0, 100_000, ImportProblem.NotReadable)]
    [InlineData(100_000, 1, 100_000, ImportProblem.TooLarge)]
    public void A_table_with_too_many_values_is_refused_before_it_is_read(int rows, byte columnSize, int shapes, ImportProblem problem)
    {
        const int columns = 400;
        var rowSize = 1 + (columns * columnSize);
        var start = 32 + (columns * 32) + 1;
        var table = new byte[start + (rows * rowSize)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(4), rows);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(8), (ushort)start);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(10), (ushort)rowSize);
        for (var i = 0; i < columns; i++)
        {
            table[32 + (i * 32)] = (byte)'A';
            table[32 + (i * 32) + 16] = columnSize;
        }

        table[start - 1] = 0x0D;
        var before = GC.GetAllocatedBytesForCurrentThread();

        var exception = Assert.Throws<ImportFileException>(() => AttributeTable.Read(table, null, shapes));

        Assert.Equal(problem, exception.Problem);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1_000_000);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a zip file")]
    public void Other_files_are_refused(string content) =>
        AssertRefused(ImportProblem.NotReadable, System.Text.Encoding.ASCII.GetBytes(content));

    [Theory]
    [InlineData("")]
    [InlineData("GEOGCS[")]
    [InlineData("GEOGCS[\"a")]
    [InlineData("PROJCS[\"a\",GEOGCS[\"b\",DATUM[\"D_WGS_1984\",SPHEROID[\"c\",1]]]]")]
    public void A_damaged_coordinate_system_is_refused(string text) =>
        Assert.Throws<ImportFileException>(() => CoordinateSystem.Read(text));

    [Fact]
    public void Deeply_nested_brackets_are_refused() =>
        Assert.Throws<ImportFileException>(() => CoordinateSystem.Read(string.Concat(Enumerable.Repeat("A[", 10_000))));

    /// <summary>Whatever is damaged, the file is refused or read, and no other error occurs.</summary>
    [Fact]
    public void Damaged_files_never_cause_another_error()
    {
        var files = Unpack("shapes");
        var random = new Random(11);
        var refused = 0;
        for (var round = 0; round < 3_000; round++)
        {
            var target = random.Next(files.Count);
            var content = files[target].Content.ToArray();
            for (var change = random.Next(1, 4); change > 0; change--)
            {
                // Mostly in the headers, where the lengths are.
                var at = random.Next(random.Next(2) == 0 ? Math.Min(content.Length, 200) : content.Length);
                content[at] = random.Next(3) switch { 0 => (byte)0xFF, 1 => (byte)0, _ => (byte)random.Next(256) };
            }

            if (random.Next(5) == 0)
            {
                content = content[..random.Next(content.Length)];
            }

            var damaged = files.Select((file, i) => i == target ? (file.Name, content) : file);
            try
            {
                new ShapefileReader().Read(Pack(damaged));
            }
            catch (ImportFileException)
            {
                refused++;
            }
        }

        Assert.InRange(refused, 300, 2_999);
    }

    private static ImportFile Read(string name) => new ShapefileReader().Read(LoadFile(name));

    private static byte[] LoadFile(string name) => File.ReadAllBytes(Path.Combine(Folder, name + ".zip"));

    private static ImportArea Area(ImportFile import, string note) => Assert.Single(import.Areas, area => area.Values[6] == note);

    private static (int Part, int Parts, int Holes)[] Parts(ImportFile import, string note) =>
        [.. import.Areas.Where(area => area.Values[6] == note).Select(area => (area.Part, area.Parts, area.Boundary.Holes.Count))];

    private static ImportFileException AssertRefused(ImportProblem problem, byte[] data)
    {
        var exception = Assert.Throws<ImportFileException>(() => new ShapefileReader().Read(data));
        Assert.Equal(problem, exception.Problem);
        return exception;
    }

    private static List<(string Name, byte[] Content)> Unpack(string name)
    {
        using var zip = new ZipArchive(new MemoryStream(LoadFile(name)));
        return [.. zip.Entries.Select(entry => (entry.FullName, Bytes(entry)))];
    }

    private static byte[] Repack(string name, Func<List<(string Name, byte[] Content)>, IEnumerable<(string Name, byte[] Content)>> change) =>
        Pack(change(Unpack(name)));

    private static byte[] Pack(IEnumerable<(string Name, byte[] Content)> files)
    {
        using var target = new MemoryStream();
        using (var zip = new ZipArchive(target, ZipArchiveMode.Create))
        {
            foreach (var (name, content) in files)
            {
                using var stream = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
                stream.Write(content);
            }
        }

        return target.ToArray();
    }

    private static byte[] Bytes(ZipArchiveEntry entry)
    {
        using var source = entry.Open();
        using var target = new MemoryStream();
        source.CopyTo(target);
        return target.ToArray();
    }

    private static double Distance(GeoPoint a, GeoPoint b)
    {
        const double metres = Math.PI / 180 * 6_371_000;
        var x = (a.Longitude - b.Longitude) * metres * Math.Cos(b.Latitude * Math.PI / 180);
        var y = (a.Latitude - b.Latitude) * metres;
        return Math.Sqrt((x * x) + (y * y));
    }
}
