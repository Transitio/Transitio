namespace Transitio.Office;
 
internal sealed class ExcelImage
{
    internal ExcelImage(byte[] bytes, OfficeImageFormat format, int row, int column, double widthPoints, double heightPoints)
    {
        Bytes = bytes;
        Format = format;
        Row = row;
        Column = column;
        WidthPoints = widthPoints;
        HeightPoints = heightPoints;
    }
 
    internal byte[] Bytes { get; }
    internal OfficeImageFormat Format { get; }
 
    /// <summary>1-based anchor cell, matching the rest of <see cref="ExcelSheetBuilder"/>'s coordinates.</summary>
    internal int Row { get; }
    internal int Column { get; }
    internal double WidthPoints { get; }
    internal double HeightPoints { get; }
}