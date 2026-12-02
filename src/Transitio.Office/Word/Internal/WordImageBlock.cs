namespace Transitio.Office;
 
internal sealed class WordImageBlock : IWordBlock
{
    internal WordImageBlock(byte[] bytes, OfficeImageFormat format, double widthPoints, double heightPoints)
    {
        Bytes = bytes;
        Format = format;
        WidthPoints = widthPoints;
        HeightPoints = heightPoints;
    }
 
    internal byte[] Bytes { get; }
    internal OfficeImageFormat Format { get; }
    internal double WidthPoints { get; }
    internal double HeightPoints { get; }
}