namespace Transitio.Office;
 
/// <summary>The built, in-memory representation of a PDF document, produced by <see cref="PdfDocumentBuilder.Build"/>.</summary>
public sealed class PdfDocument
{
    private readonly IReadOnlyList<PdfPage> _pages;
 
    internal PdfDocument(IReadOnlyList<PdfPage> pages)
    {
        _pages = pages;
    }
 
    /// <summary>Serializes the document to <paramref name="destination"/> as PDF bytes, without closing it.</summary>
    public void WriteTo(Stream destination)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        var bytes = PdfFileWriter.Write(_pages);
        destination.Write(bytes, 0, bytes.Length);
    }
}