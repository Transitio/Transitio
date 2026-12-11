using System.Globalization;
 
namespace Transitio.Office;
 
// Header/footer text repeated on every page. The font/size/color are copied out of the caller's
// PdfTextStyle at the time it's set, so mutating that style object afterwards can't change it.
internal sealed record PdfRunningText(string Text, PdfStandardFont Font, double FontSize, PdfColor Color, PdfTextAlignment Alignment);
 
internal static class PdfRunningTextLayout
{
    // Headers and footers sit this far from the top/bottom page edge and are inset horizontally by
    // an inch, matching the default flow margins.
    internal const double EdgeMargin = 36;
    internal const double HorizontalMargin = 72;
 
    // {page} and {pages} are only known once the whole document is assembled, so substitution
    // happens here, at write time, per page.
    internal static PdfTextOp CreateOp(PdfRunningText running, PdfPageSize size, int pageNumber, int pageCount, bool isHeader)
    {
        var content = running.Text
            .Replace("{page}", pageNumber.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{pages}", pageCount.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
 
        var width = StandardFonts.MeasureWidth(content, running.Font, running.FontSize);
        var x = running.Alignment switch
        {
            PdfTextAlignment.Left => HorizontalMargin,
            PdfTextAlignment.Center => (size.WidthPoints - width) / 2,
            _ => size.WidthPoints - HorizontalMargin - width,
        };
        var y = isHeader ? size.HeightPoints - EdgeMargin - running.FontSize : EdgeMargin;
 
        return new PdfTextOp(content, x, y, running.Font, running.FontSize, running.Color);
    }
}