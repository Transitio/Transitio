using system.Linq;
namespace Transitio.Office;
 
/// <summary>The built, in-memory representation of a PDF document, produced by <see cref="PdfDocumentBuilder.Build"/>.</summary>
public sealed class PdfDocument
{
    private readonly IReadOnlyList<PdfPage> _pages;
    private readonly PdfRunningText? _header;
    private readonly PdfRunningText? _footer;
 
    internal PdfDocument(IReadOnlyList<PdfPage> pages, PdfRunningText? header, PdfRunningText? footer)
    {
        _pages = pages;
        _header = header;
        _footer = footer;
    }
 
    /// <summary>Serializes the document to <paramref name="destination"/> as PDF bytes, without closing it.</summary>
    public void WriteTo(Stream destination)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        var bytes = PdfFileWriter.Write(_pages, _header, _footer);
        destination.Write(bytes, 0, bytes.Length);
    }
}
