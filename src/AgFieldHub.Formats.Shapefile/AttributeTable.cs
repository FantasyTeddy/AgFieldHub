using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Unicode;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>Reads the table of a <c>.dbf</c> file (dBASE III), with every value as text.</summary>
/// <param name="Columns">The names of the columns.</param>
/// <param name="Rows">The values of each row, or null for a deleted row.</param>
internal sealed record AttributeTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>?> Rows)
{
    /// <summary>
    /// The largest number of values. A column can be one character wide, so a small file could otherwise fill the memory.
    /// </summary>
    public const int MaximumValues = 2_000_000;

    private const int HeaderSize = 32;
    private const int DescriptorSize = 32;
    private const byte EndOfColumns = 0x0D;
    private const byte Deleted = (byte)'*';

    private static readonly Encoding Western = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    /// <param name="data">The content of the file.</param>
    /// <param name="codePage">The content of the <c>.cpg</c> file, which names the encoding, if there is one.</param>
    /// <param name="shapeCount">The number of shapes, which is also the number of rows.</param>
    public static AttributeTable Read(ReadOnlySpan<byte> data, string? codePage, int shapeCount)
    {
        if (data.Length < HeaderSize)
        {
            throw Damaged();
        }

        var rowCount = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        var dataStart = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        var rowSize = BinaryPrimitives.ReadUInt16LittleEndian(data[10..]);
        if (dataStart > data.Length || rowSize == 0 || rowCount * (long)rowSize > data.Length - dataStart)
        {
            throw Damaged();
        }

        if (rowCount != shapeCount)
        {
            throw new ImportFileException(ImportProblem.NotReadable, "The numbers of shapes and rows differ.");
        }

        // The texts decide about the encoding, without the numbers between them.
        var isUtf8 = Utf8.IsValid(data[dataStart..]);
        for (var at = HeaderSize; at + DescriptorSize <= dataStart && data[at] != EndOfColumns; at += DescriptorSize)
        {
            isUtf8 &= Utf8.IsValid(NameAt(data, at));
        }

        var encoding = FindEncoding(codePage) ?? (isUtf8 ? Encoding.UTF8 : Western);
        var columns = new List<Column>();
        var position = 1;
        for (var at = HeaderSize; at + DescriptorSize <= dataStart && data[at] != EndOfColumns; at += DescriptorSize)
        {
            var size = (int)data[at + 16];
            // A column without a size has no values.
            if (size > 0)
            {
                columns.Add(new Column(encoding.GetString(NameAt(data, at)).Trim(), (char)data[at + 11], position, size));
                position += size;
            }
        }

        if (position > rowSize)
        {
            throw Damaged();
        }

        if (rowCount * (long)columns.Count > MaximumValues)
        {
            throw new ImportFileException(ImportProblem.TooLarge);
        }

        var rows = new List<IReadOnlyList<string>?>((int)rowCount);
        for (var i = 0; i < rowCount; i++)
        {
            var row = data.Slice(dataStart + (i * rowSize), rowSize);
            rows.Add(row[0] == Deleted ? null : ReadRow(row, columns, encoding));
        }

        return new AttributeTable([.. columns.Select(column => column.Name)], rows);
    }

    private static ReadOnlySpan<byte> NameAt(ReadOnlySpan<byte> data, int descriptor)
    {
        var name = data.Slice(descriptor, 11);
        var end = name.IndexOf((byte)0);
        return end < 0 ? name : name[..end];
    }

    private static string[] ReadRow(ReadOnlySpan<byte> row, List<Column> columns, Encoding encoding)
    {
        var values = new string[columns.Count];
        for (var i = 0; i < values.Length; i++)
        {
            var column = columns[i];
            values[i] = ToText(encoding.GetString(row.Slice(column.Start, column.Size)).Trim('\0', ' '), column.Type);
        }

        return values;
    }

    private static string ToText(string value, char type) => type switch
    {
        'N' or 'F' => ToNumber(value),
        'D' when DateOnly.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) =>
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        'D' when value.All(digit => digit == '0') => string.Empty,
        'L' when value == "?" => string.Empty,
        _ => value,
    };

    /// <summary>
    /// A number without the zeros that only fill the column: "5.6800" is "5.68". Programs write asterisks if a number does not
    /// fit into its column.
    /// </summary>
    private static string ToNumber(string value) =>
        value.StartsWith('*') ? string.Empty
        : decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number.ToString("0.############", CultureInfo.InvariantCulture)
            : value;

    /// <summary>
    /// The encoding of the texts that the <c>.cpg</c> file names. Without it, or if it names an unknown one, it is UTF-8 if the
    /// texts are valid UTF-8, and otherwise the encoding of Western European Windows.
    /// </summary>
    private static Encoding? FindEncoding(string? codePage)
    {
        var name = codePage?.Trim().ToUpperInvariant() ?? string.Empty;
        if (name is "UTF-8" or "UTF8" or "65001")
        {
            return Encoding.UTF8;
        }

        var digits = new string([.. name.Where(char.IsAsciiDigit)]);
        if (name.StartsWith("ISO", StringComparison.Ordinal) || name.StartsWith("8859", StringComparison.Ordinal))
        {
            // "ISO-8859-1", "ISO 88591" and "88591" all occur. The code page of ISO 8859-n is 28590 + n.
            var part = digits.StartsWith("8859", StringComparison.Ordinal) ? digits[4..] : string.Empty;
            digits = int.TryParse(part, CultureInfo.InvariantCulture, out var number) ? (28590 + number).ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        if (int.TryParse(digits, CultureInfo.InvariantCulture, out var page)
            && page is > 0 and < 65000
            && CodePagesEncodingProvider.Instance.GetEncoding(page) is { } encoding)
        {
            return encoding;
        }

        return null;
    }

    private static ImportFileException Damaged() => new(ImportProblem.NotReadable, "The .dbf file is damaged.");

    private sealed record Column(string Name, char Type, int Start, int Size);
}
