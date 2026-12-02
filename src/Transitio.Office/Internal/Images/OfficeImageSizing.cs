namespace Transitio.Office;
 
// Shared "natural size" convention for all three formats: when a caller doesn't specify an
// explicit display size for an image, its pixel dimensions are interpreted at 96 DPI (the
// common modern default most tools use) and converted to points, so a given image defaults to
// the same physical size regardless of which format it's embedded in.
internal static class OfficeImageSizing
{
    private const double PointsPerInch = 72.0;
    private const double PixelsPerInchDefault = 96.0;
 
    internal static double PixelsToPoints(int pixels) => pixels * PointsPerInch / PixelsPerInchDefault;
}