namespace Transitio.Office;
 
/// <summary>
/// Configures the cells of a single worksheet within an <see cref="ExcelWorkbookBuilder"/>.
/// </summary>
/// <remarks>
/// Row and column indices are 1-based throughout the public API (row 1 is Excel's row 1,
/// column 1 is column "A"), matching both how spreadsheets are normally described and how
/// the underlying XML addresses cells.
/// </remarks>
public sealed class ExcelSheetBuilder
{
    private readonly SortedDictionary<(int Row, int Column), ExcelCellValue> _cells =
        new(Comparer<(int Row, int Column)>.Create((a, b) =>
            a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.Column.CompareTo(b.Column)));
    private readonly List<ExcelImage> _images = new();
    private readonly Dictionary<(int Row, int Column), ExcelCellStyle> _styles = new();
    private readonly SortedDictionary<int, double> _columnWidths = new();
    private readonly SortedDictionary<int, double> _rowHeights = new();
    private readonly List<ExcelCellRange> _mergedRanges = new();
    private int _nextRow = 1;
 
    internal ExcelSheetBuilder(string name)
    {
        Name = name;
    }
 
    internal string Name { get; }
    internal IReadOnlyDictionary<(int Row, int Column), ExcelCellValue> Cells => _cells;
    internal IReadOnlyList<ExcelImage> Images => _images;
    internal IReadOnlyDictionary<(int Row, int Column), ExcelCellStyle> Styles => _styles;
    internal IReadOnlyDictionary<int, double> ColumnWidths => _columnWidths;
    internal IReadOnlyDictionary<int, double> RowHeights => _rowHeights;
    internal IReadOnlyList<ExcelCellRange> MergedRanges => _mergedRanges;
    internal int FrozenRows { get; private set; }
    internal int FrozenColumns { get; private set; }
    internal bool HasFormulas => _cells.Values.Any(v => v.Kind == ExcelCellKind.Formula);
 
    /// <summary>Sets a cell's text value.</summary>
    public ExcelSheetBuilder SetCell(int row, int column, string value)
    {
        if (value == null)
            throw new ArgumentNullException(nameof(value));
        return SetCellCore(row, column, ExcelCellValue.FromString(value));
    }
 
    /// <summary>Sets a cell's numeric value.</summary>
    public ExcelSheetBuilder SetCell(int row, int column, double value)
        => SetCellCore(row, column, ExcelCellValue.FromNumber(value));
 
    /// <summary>Sets a cell's boolean value.</summary>
    public ExcelSheetBuilder SetCell(int row, int column, bool value)
        => SetCellCore(row, column, ExcelCellValue.FromBoolean(value));
 
    /// <summary>
    /// Sets a cell's date value. It is stored as an Excel serial date and shown as
    /// <c>yyyy-mm-dd</c> unless the cell is given another number format via
    /// <see cref="SetStyle(int, int, Action{ExcelCellStyle})"/>. Dates before 1900-01-01 aren't
    /// representable in Excel and throw <see cref="ArgumentOutOfRangeException"/>.
    /// </summary>
    public ExcelSheetBuilder SetCell(int row, int column, DateTime value)
        => SetCellCore(row, column, ExcelCellValue.FromDate(value));
 
    /// <summary>
    /// Sets a cell's value from a <see langword="string"/>, <see langword="bool"/>,
    /// <see cref="DateTime"/>, <see cref="DateTimeOffset"/> (its wall-clock time is stored), or
    /// any convertible numeric type. A <see langword="null"/> <paramref name="value"/> throws -
    /// use <see cref="AddRow"/> if you need to skip cells. Unsupported types throw
    /// <see cref="NotSupportedException"/>.
    /// </summary>
    public ExcelSheetBuilder SetCell(int row, int column, object value)
        => SetCellCore(row, column, ExcelCellValue.FromObject(value));
 
    /// <summary>Sets a cell's text value using an A1-style reference, e.g. "B2".</summary>
    public ExcelSheetBuilder SetCell(string cellReference, string value)
    {
        var (row, column) = ExcelCellReference.Parse(cellReference);
        return SetCell(row, column, value);
    }
 
    /// <summary>Sets a cell's numeric value using an A1-style reference, e.g. "B2".</summary>
    public ExcelSheetBuilder SetCell(string cellReference, double value)
    {
        var (row, column) = ExcelCellReference.Parse(cellReference);
        return SetCell(row, column, value);
    }
 
    /// <summary>Sets a cell's boolean value using an A1-style reference, e.g. "B2".</summary>
    public ExcelSheetBuilder SetCell(string cellReference, bool value)
    {
        var (row, column) = ExcelCellReference.Parse(cellReference);
        return SetCell(row, column, value);
    }
 
    /// <summary>Sets a cell's date value using an A1-style reference, e.g. "B2". See
    /// <see cref="SetCell(int, int, DateTime)"/>.</summary>
    public ExcelSheetBuilder SetCell(string cellReference, DateTime value)
    {
        var (row, column) = ExcelCellReference.Parse(cellReference);
        return SetCell(row, column, value);
    }
 
    /// <summary>Sets a cell's value using an A1-style reference, e.g. "B2". See the
    /// <see cref="SetCell(int, int, object)"/> overload for accepted value types.</summary>
    public ExcelSheetBuilder SetCell(string cellReference, object value)
    {
        var (row, column) = ExcelCellReference.Parse(cellReference);
        return SetCell(row, column, value);
    }
 
    /// <summary>
    /// Sets a cell to a formula such as <c>"SUM(A1:A10)"</c> (a leading "=" is accepted and
    /// ignored). No result is stored in the file: Excel calculates it when the workbook is opened.
    /// </summary>
    public ExcelSheetBuilder SetFormula(int row, int column, string formula)
    {
        if (formula == null)
            throw new ArgumentNullException(nameof(formula));
        return SetCellCore(row, column, ExcelCellValue.FromFormula(formula));
    }
 
    /// <summary>Sets a cell to a formula using an A1-style reference, e.g. "B2".
    /// See <see cref="SetFormula(int, int, string)"/>.</summary>
    public ExcelSheetBuilder SetFormula(string cellReference, string formula)
    {
        var (row, column) = ExcelCellReference.Parse(cellReference);
        return SetFormula(row, column, formula);
    }
 
    /// <summary>
    /// Formats one cell. Styling is separate from the cell's value, so it works on cells that have
    /// no value too. Calling this again for the same cell adds to its existing style.
    /// </summary>
    public ExcelSheetBuilder SetStyle(int row, int column, Action<ExcelCellStyle> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
        ValidateRow(row);
        ValidateColumn(column);
 
        configure(GetOrCreateStyle(row, column));
        return this;
    }
 
    /// <summary>
    /// Formats a single cell ("B2") or every cell in a range ("A1:C1" - the practical way to style
    /// a header row). A range may cover at most 100,000 cells.
    /// </summary>
    public ExcelSheetBuilder SetStyle(string cellOrRange, Action<ExcelCellStyle> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
        var range = ParseValidatedRange(cellOrRange, nameof(cellOrRange));
 
        if (range.CellCount > ExcelLimits.MaxStyledRangeCells)
            throw new ArgumentException(
                $"Range '{cellOrRange}' covers {range.CellCount:N0} cells; styling is limited to {ExcelLimits.MaxStyledRangeCells:N0} cells per call.",
                nameof(cellOrRange));
 
        for (var row = range.FirstRow; row <= range.LastRow; row++)
            for (var column = range.FirstColumn; column <= range.LastColumn; column++)
                configure(GetOrCreateStyle(row, column));
        return this;
    }
 
    /// <summary>Sets a column's width, in characters (roughly the number of digits that fit).</summary>
    public ExcelSheetBuilder SetColumnWidth(int column, double widthInCharacters)
    {
        ValidateColumn(column);
        if (double.IsNaN(widthInCharacters) || widthInCharacters < 0 || widthInCharacters > ExcelLimits.MaxColumnWidth)
            throw new ArgumentOutOfRangeException(nameof(widthInCharacters), widthInCharacters,
                $"Column width must be between 0 and {ExcelLimits.MaxColumnWidth} characters.");
 
        _columnWidths[column] = widthInCharacters;
        return this;
    }
 
    /// <summary>Sets a row's height, in points.</summary>
    public ExcelSheetBuilder SetRowHeight(int row, double heightInPoints)
    {
        ValidateRow(row);
        if (double.IsNaN(heightInPoints) || heightInPoints < 0 || heightInPoints > ExcelLimits.MaxRowHeight)
            throw new ArgumentOutOfRangeException(nameof(heightInPoints), heightInPoints,
                $"Row height must be between 0 and {ExcelLimits.MaxRowHeight} points.");
 
        _rowHeights[row] = heightInPoints;
        return this;
    }
 
    /// <summary>
    /// Merges a range such as "A1:C1" into one cell, which shows the top-left cell's content.
    /// The range must cover at least two cells and must not overlap a range merged earlier
    /// (Excel reports such a file as corrupt).
    /// </summary>
    public ExcelSheetBuilder MergeCells(string range)
    {
        var parsed = ParseValidatedRange(range, nameof(range));
        if (parsed.IsSingleCell)
            throw new ArgumentException($"Range '{range}' covers a single cell; a merge needs at least two.", nameof(range));
 
        var clash = _mergedRanges.FirstOrDefault(existing => existing.Overlaps(parsed));
        if (clash != default)
            throw new ArgumentException($"Range '{range}' overlaps the already-merged range '{clash.ToReference()}'.", nameof(range));
 
        _mergedRanges.Add(parsed);
        return this;
    }
 
    /// <summary>
    /// Freezes the first <paramref name="rows"/> rows and/or <paramref name="columns"/> columns so
    /// they stay visible while the rest of the sheet scrolls. Pass 0 and 0 to remove the freeze.
    /// </summary>
    public ExcelSheetBuilder FreezePanes(int rows, int columns)
    {
        if (rows < 0 || rows >= ExcelLimits.MaxRow)
            throw new ArgumentOutOfRangeException(nameof(rows), rows, $"Frozen rows must be between 0 and {ExcelLimits.MaxRow - 1}.");
        if (columns < 0 || columns >= ExcelLimits.MaxColumn)
            throw new ArgumentOutOfRangeException(nameof(columns), columns, $"Frozen columns must be between 0 and {ExcelLimits.MaxColumn - 1}.");
 
        FrozenRows = rows;
        FrozenColumns = columns;
        return this;
    }
 
    /// <summary>
    /// Appends a row at the next sequential row index, one cell per value, starting at
    /// column 1. A <see langword="null"/> entry leaves that cell blank (no cell element is
    /// written) rather than throwing.
    /// </summary>
    public ExcelSheetBuilder AddRow(params object?[] values)
    {
        if (values == null)
            throw new ArgumentNullException(nameof(values));
 
        var row = _nextRow;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is null)
                continue;
            SetCellCore(row, i + 1, ExcelCellValue.FromObject(values[i]!));
        }
        _nextRow = row + 1;
        return this;
    }
 
    /// <summary>Anchors a PNG or JPEG image's top-left corner at the given 1-based cell, loaded
    /// from <paramref name="path"/>. If <paramref name="widthPoints"/>/<paramref name="heightPoints"/>
    /// aren't given, the display size defaults to the image's pixel dimensions at 96 DPI.</summary>
    public ExcelSheetBuilder AddImage(string path, int row, int column, double? widthPoints = null, double? heightPoints = null)
    {
        if (path == null)
            throw new ArgumentNullException(nameof(path));
        return AddImage(File.ReadAllBytes(path), row, column, widthPoints, heightPoints);
    }
 
    /// <summary>Anchors a PNG or JPEG image's top-left corner at the given 1-based cell, read fully from <paramref name="stream"/>.</summary>
    public ExcelSheetBuilder AddImage(Stream stream, int row, int column, double? widthPoints = null, double? heightPoints = null)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return AddImage(memory.ToArray(), row, column, widthPoints, heightPoints);
    }
 
    /// <summary>Anchors a PNG or JPEG image's top-left corner at the given 1-based cell.</summary>
    public ExcelSheetBuilder AddImage(byte[] imageBytes, int row, int column, double? widthPoints = null, double? heightPoints = null)
    {
        if (imageBytes == null)
            throw new ArgumentNullException(nameof(imageBytes));
        if (row < 1 || row > ExcelLimits.MaxRow)
            throw new ArgumentOutOfRangeException(nameof(row), row, $"Row must be between 1 and {ExcelLimits.MaxRow}.");
        if (column < 1 || column > ExcelLimits.MaxColumn)
            throw new ArgumentOutOfRangeException(nameof(column), column, $"Column must be between 1 and {ExcelLimits.MaxColumn}.");
 
        // Defensive copy - Build() re-reads this array later, so the caller mutating or
        // reusing their buffer afterward must not corrupt the output.
        imageBytes = (byte[])imageBytes.Clone();
 
        var metadata = OfficeImageReader.ReadMetadata(imageBytes);
        var width = widthPoints ?? OfficeImageSizing.PixelsToPoints(metadata.PixelWidth);
        var height = heightPoints ?? OfficeImageSizing.PixelsToPoints(metadata.PixelHeight);
        _images.Add(new ExcelImage(imageBytes, metadata.Format, row, column, width, height));
        return this;
    }
 
    private static void ValidateRow(int row)
    {
        if (row < 1 || row > ExcelLimits.MaxRow)
            throw new ArgumentOutOfRangeException(nameof(row), row, $"Row must be between 1 and {ExcelLimits.MaxRow}.");
    }
 
    private static void ValidateColumn(int column)
    {
        if (column < 1 || column > ExcelLimits.MaxColumn)
            throw new ArgumentOutOfRangeException(nameof(column), column, $"Column must be between 1 and {ExcelLimits.MaxColumn}.");
    }
 
    private static ExcelCellRange ParseValidatedRange(string cellOrRange, string parameterName)
    {
        if (cellOrRange == null)
            throw new ArgumentNullException(parameterName);
 
        var range = ExcelCellReference.ParseRange(cellOrRange);
        ValidateRow(range.FirstRow);
        ValidateRow(range.LastRow);
        ValidateColumn(range.FirstColumn);
        ValidateColumn(range.LastColumn);
        return range;
    }
 
    private ExcelCellStyle GetOrCreateStyle(int row, int column)
    {
        if (!_styles.TryGetValue((row, column), out var style))
        {
            style = new ExcelCellStyle();
            _styles[(row, column)] = style;
        }
        return style;
    }
 
    private ExcelSheetBuilder SetCellCore(int row, int column, ExcelCellValue value)
    {
        ValidateRow(row);
        ValidateColumn(column);
 
        _cells[(row, column)] = value;
        if (row >= _nextRow)
            _nextRow = row + 1;
        return this;
    }
}