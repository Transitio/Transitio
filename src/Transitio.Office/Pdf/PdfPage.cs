namespace Transitio.Office;
 
internal sealed class PdfPage
{
    internal PdfPage(PdfPageSize size)
    {
        Size = size;
    }
 
    internal PdfPageSize Size { get; }
    internal List<IPdfContentOp> Ops { get; } = new();
    internal List<PdfLinkAnnotation> Annotations { get; } = new();
 
    internal IEnumerable<PdfStandardFont> FontsUsed => Ops.OfType<PdfTextOp>().Select(op => op.Font).Distinct();
    internal IEnumerable<byte[]> ImagesUsed => Ops.OfType<PdfImageOp>().Select(op => op.ImageBytes).Distinct(ByteArrayComparer.Instance);
}