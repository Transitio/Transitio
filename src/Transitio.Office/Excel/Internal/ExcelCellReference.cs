using System.Globalization;
 
namespace Transitio.Office;
 
// A1-style cell reference conversion. Column letters use the standard base-26
// "bijective numeration" (no digit for zero), so column 26 is "Z" and the next
// column is "AA", not "A0".
internal static class ExcelCellReference
{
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
        }
 
        if (!int.TryParse(reference.AsSpan(i), NumberStyles.None, CultureInfo.InvariantCulture, out var row) || row < 1)
            throw new FormatException($"'{reference}' is not a valid A1-style cell reference.");
 
        return (row, column);
    }
}