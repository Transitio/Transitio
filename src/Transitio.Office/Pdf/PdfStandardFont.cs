namespace Transitio.Office;
 
/// <summary>One of the 12 non-symbol standard PDF fonts. No embedding is required for these -
/// every PDF-capable viewer understands them natively.</summary>
public enum PdfStandardFont
{
    Helvetica,
    HelveticaBold,
    HelveticaOblique,
    HelveticaBoldOblique,
    TimesRoman,
    TimesBold,
    TimesItalic,
    TimesBoldItalic,
    Courier,
    CourierBold,
    CourierOblique,
    CourierBoldOblique,
}