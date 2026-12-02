namespace Transitio.Office;
 
internal sealed record OfficeImageMetadata(OfficeImageFormat Format, int PixelWidth, int PixelHeight, bool HasAlpha, bool IsGrayscale);
 