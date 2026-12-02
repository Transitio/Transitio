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
    private int _nextRow = 1;
 
    internal ExcelSheetBuilder(string name)
    {
        Name = name;
    }
 
    internal string Name { get; }
    internal IReadOnlyDictionary<(int Row, int Column), ExcelCellValue> Cells => _cells;
    internal IReadOnlyList<ExcelImage> Images => _images;
 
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
    /// Sets a cell's value from a <see langword="string"/>, <see langword="bool"/>, or any
    /// convertible numeric type. A <see langword="null"/> <paramref name="value"/> throws -
    /// use <see cref="AddRow"/> if you need to skip cells. Unsupported types, including
    /// <see cref="DateTime"/> and <see cref="DateTimeOffset"/> (not supported in this version),
    /// throw <see cref="NotSupportedException"/>.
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
 
    /// <summary>Sets a cell's value using an A1-style reference, e.g. "B2". See the
    /// <see cref="SetCell(int, int, object)"/> overload for accepted value types.</summary>
    public ExcelSheetBuilder SetCell(string cellReference, object value)
    {
        var (row, column) = ExcelCellReference.Parse(cellReference);
        return SetCell(row, column, value);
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
 
    private ExcelSheetBuilder SetCellCore(int row, int column, ExcelCellValue value)
    {
        if (row < 1 || row > ExcelLimits.MaxRow)
            throw new ArgumentOutOfRangeException(nameof(row), row, $"Row must be between 1 and {ExcelLimits.MaxRow}.");
        if (column < 1 || column > ExcelLimits.MaxColumn)
            throw new ArgumentOutOfRangeException(nameof(column), column, $"Column must be between 1 and {ExcelLimits.MaxColumn}.");
 
        _cells[(row, column)] = value;
        if (row >= _nextRow)
            _nextRow = row + 1;
        return this;
    }
}