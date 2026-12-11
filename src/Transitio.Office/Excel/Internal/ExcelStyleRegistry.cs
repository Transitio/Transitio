namespace Transitio.Office;
 
// Builds the workbook-wide tables that xl/styles.xml needs and hands out the `s` (cellXfs) index
// for each distinct style. Index 0 of every table is the SpreadsheetML default Excel itself
// assumes: font 0 is the default font, fills 0 and 1 are the reserved "none" and "gray125"
// patterns (so real solid fills start at 2), border 0 is empty, and xf 0 is the unstyled cell.
internal sealed class ExcelStyleRegistry
{
    private const double DefaultFontSize = 11;
    private const int FirstCustomNumberFormatId = 164;
    private const int ReservedFillCount = 2;
 
    private static readonly Dictionary<string, int> BuiltInNumberFormats = new(StringComparer.Ordinal)
    {
        ["General"] = 0,
        ["0"] = 1,
        ["0.00"] = 2,
        ["#,##0"] = 3,
        ["#,##0.00"] = 4,
        ["0%"] = 9,
        ["0.00%"] = 10,
    };
 
    private readonly List<ExcelFontDef> _fonts = new() { new ExcelFontDef(false, false, DefaultFontSize, null) };
    private readonly List<string> _solidFillColors = new();
    private readonly List<string> _customNumberFormats = new();
    private readonly List<ExcelXfDef> _xfs = new() { new ExcelXfDef(0, 0, 0, 0, null, false) };
    // Lookup tables so each GetStyleIndex call is O(1) - a linear IndexOf made 64,000 distinct styles quadratic.
    private readonly Dictionary<ExcelXfDef, int> _xfIndexes = new() { [new ExcelXfDef(0, 0, 0, 0, null, false)] = 0 };
    private readonly Dictionary<ExcelFontDef, int> _fontIndexes = new() { [new ExcelFontDef(false, false, DefaultFontSize, null)] = 0 };
    private readonly Dictionary<string, int> _fillIndexes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _numberFormatIndexes = new(StringComparer.Ordinal);
    private bool _usesBorders;
 
    internal IReadOnlyList<ExcelFontDef> Fonts => _fonts;
    internal IReadOnlyList<string> SolidFillColors => _solidFillColors;
    internal IReadOnlyList<string> CustomNumberFormats => _customNumberFormats;
    internal IReadOnlyList<ExcelXfDef> Xfs => _xfs;
    internal bool UsesBorders => _usesBorders;
    internal static int CustomNumberFormatIdStart => FirstCustomNumberFormatId;
 
    // The registry only ever grows, so an index handed out earlier stays valid for the whole build.
    internal int GetStyleIndex(ExcelStyleSpec spec)
    {
        if (spec == ExcelStyleSpec.Default)
            return 0;
 
        var xf = new ExcelXfDef(
            NumberFormatId: spec.NumberFormat == null ? 0 : GetNumberFormatId(spec.NumberFormat),
            FontId: GetFontId(spec),
            FillId: spec.FillColorHex == null ? 0 : GetFillId(spec.FillColorHex),
            BorderId: GetBorderId(spec.Borders),
            Alignment: spec.HorizontalAlignment,
            WrapText: spec.WrapText);
 
        if (_xfIndexes.TryGetValue(xf, out var index))
            return index;
 
        if (_xfs.Count >= ExcelLimits.MaxCellFormats)
            throw new InvalidOperationException(
                $"A workbook can hold at most {ExcelLimits.MaxCellFormats:N0} distinct cell formats (Excel's limit); reuse styles across cells.");
 
        _xfs.Add(xf);
        _xfIndexes[xf] = _xfs.Count - 1;
        return _xfs.Count - 1;
    }
 
    private int GetFontId(ExcelStyleSpec spec)
    {
        if (!spec.Bold && !spec.Italic && spec.FontSizeInPoints == null && spec.FontColorHex == null)
            return 0;
 
        var font = new ExcelFontDef(spec.Bold, spec.Italic, spec.FontSizeInPoints ?? DefaultFontSize, spec.FontColorHex);
        if (_fontIndexes.TryGetValue(font, out var index))
            return index;
 
        _fonts.Add(font);
        _fontIndexes[font] = _fonts.Count - 1;
        return _fonts.Count - 1;
    }
 
    private int GetFillId(string colorHex)
    {
        if (!_fillIndexes.TryGetValue(colorHex, out var index))
        {
            _solidFillColors.Add(colorHex);
            index = _solidFillColors.Count - 1;
            _fillIndexes[colorHex] = index;
        }
        return ReservedFillCount + index;
    }
 
    // Only one border definition (thin on all four sides) is supported, so the table is either
    // just the empty default or the default plus that one.
    private int GetBorderId(bool borders)
    {
        if (!borders)
            return 0;
        _usesBorders = true;
        return 1;
    }
 
    private int GetNumberFormatId(string formatCode)
    {
        if (BuiltInNumberFormats.TryGetValue(formatCode, out var builtInId))
            return builtInId;
 
        if (!_numberFormatIndexes.TryGetValue(formatCode, out var index))
        {
            _customNumberFormats.Add(formatCode);
            index = _customNumberFormats.Count - 1;
            _numberFormatIndexes[formatCode] = index;
        }
        return FirstCustomNumberFormatId + index;
    }
}
 
internal sealed record ExcelFontDef(bool Bold, bool Italic, double Size, string? ColorHex);
 
internal sealed record ExcelXfDef(int NumberFormatId, int FontId, int FillId, int BorderId, ExcelHorizontalAlignment? Alignment, bool WrapText);