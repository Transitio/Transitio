using System.Globalization;
 
namespace Transitio.Office;
 
// A1-style cell reference conversion. Column letters use the standard base-26
// "bijective numeration" (no digit for zero), so column 26 is "Z" and the next
// column is "AA", not "A0".
internal static class ExcelCellReference
{
    private const int MaxParsableColumn = 1_000_000;
 
    internal static string ToColumnLetters(int column)
    {
        if (column < 1)
            throw new ArgumentOutOfRangeException(nameof(column), column, "Column must be 1 or greater.");
 
        var letters = string.Empty;
        while (column > 0)
        {
            var remainder = (column - 1) % 26;
            letters = (char)('A' + remainder) + letters;
            column = (column - 1) / 26;
        }
        return letters;
    }
 
    internal static string ToCellReference(int row, int column)
        => $"{ToColumnLetters(column)}{row.ToString(CultureInfo.InvariantCulture)}";
 
    internal static (int Row, int Column) Parse(string reference)
    {
        if (string.IsNullOrEmpty(reference))
            throw new ArgumentException("Cell reference must not be null or empty.", nameof(reference));
 
        var i = 0;
        while (i < reference.Length && char.IsLetter(reference[i]))
            i++;
 
        if (i == 0 || i == reference.Length)
            throw new FormatException($"'{reference}' is not a valid A1-style cell reference.");
 
        var column = 0;
        for (var j = 0; j < i; j++)
        {
            var ch = char.ToUpperInvariant(reference[j]);
            if (ch < 'A' || ch > 'Z')
                throw new FormatException($"'{reference}' is not a valid A1-style cell reference.");
            column = column * 26 + (ch - 'A' + 1);
 
            // Checked on every letter so the int can never overflow: a long enough string of
            // letters would otherwise wrap around into a valid-looking column and silently
            // address the wrong cell. Values past Excel's real limit but under this guard still
            // parse - the builders report those as out-of-range themselves.
            if (column > MaxParsableColumn)
                throw new FormatException($"'{reference}' is not a valid A1-style cell reference.");
        }
 
        if (!int.TryParse(reference.AsSpan(i), NumberStyles.None, CultureInfo.InvariantCulture, out var row) || row < 1)
            throw new FormatException($"'{reference}' is not a valid A1-style cell reference.");
 
        return (row, column);
    }
 
    // "A1:C3" (corners may be given in any order) or a lone "B2", normalized so the first corner
    // is the top-left. Doesn't check Excel's row/column limits - callers do that, since they own
    // the parameter name used in the error.
    internal static ExcelCellRange ParseRange(string range)
    {
        if (string.IsNullOrEmpty(range))
            throw new ArgumentException("Cell range must not be null or empty.", nameof(range));
 
        var parts = range.Split(':');
        if (parts.Length > 2)
            throw new FormatException($"'{range}' is not a valid A1-style cell range.");
 
        var first = Parse(parts[0]);
        var last = parts.Length == 2 ? Parse(parts[1]) : first;
 
        return new ExcelCellRange(
            Math.Min(first.Row, last.Row), Math.Min(first.Column, last.Column),
            Math.Max(first.Row, last.Row), Math.Max(first.Column, last.Column));
    }
}