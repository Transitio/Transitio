using System.Globalization;
 
namespace Transitio.Office;
 
internal readonly struct ExcelCellValue
{
    // Excel's serial-date system starts at 1900-01-01 = 1.
    private static readonly DateTime EarliestDate = new(1900, 1, 1);
 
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
 
    internal static ExcelCellValue FromString(string value)
    {
        if (value.Length > ExcelLimits.MaxCellTextLength)
            throw new ArgumentException(
                $"Excel cells hold at most {ExcelLimits.MaxCellTextLength:N0} characters; this text has {value.Length:N0}.", nameof(value));
        return new ExcelCellValue(ExcelCellKind.InlineString, value, 0, false);
    }
 
    internal static ExcelCellValue FromNumber(double value)
    {
        // NaN/Infinity have no valid <v> representation in SpreadsheetML - writing them would
        // silently produce a cell Excel cannot parse.
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Excel cell values must be finite numbers.");
        return new ExcelCellValue(ExcelCellKind.Number, null, value, false);
    }
 
    internal static ExcelCellValue FromBoolean(bool value) => new(ExcelCellKind.Boolean, null, 0, value);
 
    internal static ExcelCellValue FromDate(DateTime value)
    {
        if (value < EarliestDate)
            throw new ArgumentOutOfRangeException(nameof(value), value, "Excel cannot represent dates before 1900-01-01.");
 
        // OLE Automation dates count from 1899-12-30. Excel's serials match them from 1900-03-01
        // on, but Excel (inheriting a Lotus 1-2-3 bug) believes 1900 was a leap year and counts a
        // non-existent 1900-02-29, so earlier dates sit one lower than the OLE value.
        var oleDate = value.ToOADate();
        var serial = oleDate < 61 ? oleDate - 1 : oleDate;
        return new ExcelCellValue(ExcelCellKind.Date, null, serial, false);
    }
 
    // The leading '=' is how people write formulas but is not part of the stored <f> text.
    internal static ExcelCellValue FromFormula(string formula)
    {
        var text = formula.StartsWith('=') ? formula[1..] : formula;
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Formula must not be empty.", nameof(formula));
        if (text.Length > ExcelLimits.MaxFormulaLength)
            throw new ArgumentException(
                $"Excel formulas are limited to {ExcelLimits.MaxFormulaLength:N0} characters; this one has {text.Length:N0}.", nameof(formula));
        return new ExcelCellValue(ExcelCellKind.Formula, text, 0, false);
    }
 
    internal static ExcelCellValue FromObject(object? value) => value switch
    {
        null => throw new ArgumentNullException(nameof(value)),
        string s => FromString(s),
        bool b => FromBoolean(b),
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
            => FromNumber(Convert.ToDouble(value, CultureInfo.InvariantCulture)),
        DateTime d => FromDate(d),
        DateTimeOffset o => FromDate(o.DateTime),
        _ => throw new NotSupportedException($"Unsupported cell value type '{value.GetType()}'."),
    };
}