namespace Transitio.Office;
 
/// <summary>
/// Builds a SpreadsheetML (.xlsx) workbook from scratch, written using only the .NET base
/// class library - no third-party or OpenXML SDK dependency.
/// </summary>
public sealed class ExcelWorkbookBuilder
{
    private readonly List<ExcelSheetBuilder> _sheets = new();
    private readonly HashSet<string> _sheetNames = new(StringComparer.OrdinalIgnoreCase);
 
    /// <summary>Adds a new worksheet and lets <paramref name="configure"/> populate its cells.</summary>
    public ExcelWorkbookBuilder AddSheet(string name, Action<ExcelSheetBuilder> configure)
    {
        if (name == null)
            throw new ArgumentNullException(nameof(name));
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
 
        ExcelSheetNameValidator.Validate(name);
 
        if (!_sheetNames.Add(name))
            throw new ArgumentException($"A sheet named '{name}' already exists.", nameof(name));
 
        var sheet = new ExcelSheetBuilder(name);
        configure(sheet);
        _sheets.Add(sheet);
        return this;
    }
 
    /// <summary>Builds the workbook and returns it as an in-memory .xlsx byte array.</summary>
    public byte[] Build()
    {
        if (_sheets.Count == 0)
            throw new InvalidOperationException("A workbook must contain at least one sheet before it can be built.");
        return ExcelPackageWriter.Write(_sheets);
    }
 
    /// <summary>Builds the workbook and writes it to <paramref name="path"/>, overwriting if it exists.</summary>
    public void Save(string path) => File.WriteAllBytes(path, Build());
 
    /// <summary>Builds the workbook and writes it to <paramref name="path"/> asynchronously.</summary>
    public Task SaveAsync(string path, CancellationToken cancellationToken = default)
        => File.WriteAllBytesAsync(path, Build(), cancellationToken);
 
    /// <summary>Builds the workbook and writes it to <paramref name="destination"/> without closing it.</summary>
    public void Save(Stream destination)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        var bytes = Build();
        destination.Write(bytes, 0, bytes.Length);
    }
 
    /// <summary>Builds the workbook and writes it to <paramref name="destination"/> asynchronously, without closing it.</summary>
    public async Task SaveAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        var bytes = Build();
        await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }
}