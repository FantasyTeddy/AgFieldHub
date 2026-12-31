using System.Globalization;

namespace AgFieldHub.Formats.Shapefile;

/// <summary>A node of a coordinate system in well-known text, such as <c>UNIT["Meter",1.0]</c>.</summary>
internal sealed record WktNode(string Keyword, IReadOnlyList<object> Values)
{
    // A coordinate system needs four levels.
    private const int MaximumDepth = 20;

    public WktNode? Find(string keyword) => FindAll(keyword).FirstOrDefault();

    public IEnumerable<WktNode> FindAll(string keyword) =>
        Values.OfType<WktNode>().Where(node => node.Keyword.Equals(keyword, StringComparison.OrdinalIgnoreCase));

    /// <exception cref="FormatException">The value is missing or no text.</exception>
    public string Text(int index) => index < Values.Count && Values[index] is string text ? text : throw new FormatException(Keyword);

    /// <exception cref="FormatException">The value is missing or no number.</exception>
    public double Number(int index) => index < Values.Count && Values[index] is double number ? number : throw new FormatException(Keyword);

    /// <exception cref="FormatException">The text is no well-known text.</exception>
    public static WktNode Parse(string text)
    {
        var position = 0;
        return ParseNode(text, ref position, 0);
    }

    private static WktNode ParseNode(string text, ref int position, int depth)
    {
        var open = text.AsSpan(position).IndexOfAny('[', '(');
        if (open < 0 || depth > MaximumDepth)
        {
            throw new FormatException("A bracket is missing.");
        }

        var keyword = text.Substring(position, open).Trim();
        position += open + 1;
        var values = new List<object>();
        while (true)
        {
            while (position < text.Length && (char.IsWhiteSpace(text[position]) || text[position] == ','))
            {
                position++;
            }

            if (position >= text.Length)
            {
                throw new FormatException("A bracket is not closed.");
            }

            if (text[position] is ']' or ')')
            {
                position++;
                return new WktNode(keyword, values);
            }

            if (text[position] == '"')
            {
                var end = text.IndexOf('"', position + 1);
                if (end < 0)
                {
                    throw new FormatException("A quotation mark is missing.");
                }

                values.Add(text[(position + 1)..end]);
                position = end + 1;
                continue;
            }

            var length = text.AsSpan(position).IndexOfAny("[](),");
            if (length < 0)
            {
                throw new FormatException("A bracket is not closed.");
            }

            if (text[position + length] is '[' or '(')
            {
                values.Add(ParseNode(text, ref position, depth + 1));
                continue;
            }

            var word = text.Substring(position, length).Trim();
            position += length;
            values.Add(double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : word);
        }
    }
}
