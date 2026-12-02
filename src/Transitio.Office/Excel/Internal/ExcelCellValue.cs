using System.Globalization;
 
namespace Transitio.Office;
 
internal readonly struct ExcelCellValue
{
    private ExcelCellValue(ExcelCellKind kind, string? stringValue, double numberValue, bool boolValue)
    {
        Kind = kind;
        StringValue = stringValue;
        NumberValue = numberValue;
        BoolValue = boolValue;
    }
 
    internal ExcelCellKind Kind { get; }
    internal string? StringValue { get; }
    internal double NumberValue { get; }
    internal bool BoolValue { get; }
 
    internal static ExcelCellValue FromString(string value) => new(ExcelCellKind.InlineString, value, 0, false);
 
    internal static ExcelCellValue FromNumber(double value)
    {
        // NaN/Infinity have no valid <v> representation in SpreadsheetML - writing them would
        // silently produce a cell Excel cannot parse.
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Excel cell values must be finite numbers.");
        return new ExcelCellValue(ExcelCellKind.Number, null, value, false);
    }
 
    internal static ExcelCellValue FromBoolean(bool value) => new(ExcelCellKind.Boolean, null, 0, value);
 
    // Dates are intentionally unsupported in this version: a date cell requires an
    // xl/styles.xml numFmt/cellXfs entry, which this version has no reason to ship
    // otherwise (no cell ever carries an `s` attribute). See docs/office.md.
    internal static ExcelCellValue FromObject(object? value) => value switch
    {
        null => throw new ArgumentNullException(nameof(value)),
        string s => FromString(s),
        bool b => FromBoolean(b),
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
            => FromNumber(Convert.ToDouble(value, CultureInfo.InvariantCulture)),
        DateTime or DateTimeOffset
            => throw new NotSupportedException("Date values are not supported in this version of Transitio.Office."),
        _ => throw new NotSupportedException($"Unsupported cell value type '{value.GetType()}'."),
    };
}