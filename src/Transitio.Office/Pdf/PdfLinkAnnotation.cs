namespace Transitio.Office;
 
// A clickable rectangle on a page. Not a content-stream operation: it becomes its own /Annot
// object, referenced from the page's /Annots array.
internal sealed record PdfLinkAnnotation(double X, double Y, double Width, double Height, string Url);