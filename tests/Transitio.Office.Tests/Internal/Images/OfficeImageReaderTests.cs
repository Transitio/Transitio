namespace Transitio.Office.Tests;
 
public class OfficeImageReaderTests
{
    [Theory]
    [InlineData((byte)0, false)] // Grayscale
    [InlineData((byte)2, false)] // RGB
    [InlineData((byte)4, true)]  // Grayscale + alpha
    [InlineData((byte)6, true)]  // RGBA
    public void ReadMetadata_SupportedPngColorType_ReturnsExpectedMetadata(byte colorType, bool expectedHasAlpha)
    {
        var bytes = BuildPngHeader(width: 10, height: 20, bitDepth: 8, colorType: colorType, interlace: 0);
 
        var metadata = OfficeImageReader.ReadMetadata(bytes);
 
        Assert.Equal(OfficeImageFormat.Png, metadata.Format);
        Assert.Equal(10, metadata.PixelWidth);
        Assert.Equal(20, metadata.PixelHeight);
        Assert.Equal(expectedHasAlpha, metadata.HasAlpha);
    }
 
    [Fact]
    public void ReadMetadata_IndexedPng_ThrowsNotSupportedException()
    {
        var bytes = BuildPngHeader(10, 10, bitDepth: 8, colorType: 3, interlace: 0);
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(bytes));
    }
 
    [Fact]
    public void ReadMetadata_SixteenBitPng_ThrowsNotSupportedException()
    {
        var bytes = BuildPngHeader(10, 10, bitDepth: 16, colorType: 2, interlace: 0);
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(bytes));
    }
 
    [Fact]
    public void ReadMetadata_InterlacedPng_ThrowsNotSupportedException()
    {
        var bytes = BuildPngHeader(10, 10, bitDepth: 8, colorType: 2, interlace: 1);
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(bytes));
    }
 
    [Theory]
    [InlineData((byte)0xC0, 3)] // SOF0 (baseline)
    [InlineData((byte)0xC2, 3)] // SOF2 (progressive)
    [InlineData((byte)0xC0, 1)] // grayscale
    public void ReadMetadata_SupportedJpeg_ReturnsExpectedMetadata(byte sofMarker, byte numComponents)
    {
        var bytes = BuildJpegHeader(width: 64, height: 48, numComponents, sofMarker);
 
        var metadata = OfficeImageReader.ReadMetadata(bytes);
 
        Assert.Equal(OfficeImageFormat.Jpeg, metadata.Format);
        Assert.Equal(64, metadata.PixelWidth);
        Assert.Equal(48, metadata.PixelHeight);
        Assert.False(metadata.HasAlpha);
    }
 
    [Fact]
    public void ReadMetadata_CmykJpeg_ThrowsNotSupportedException()
    {
        var bytes = BuildJpegHeader(10, 10, numComponents: 4, sofMarker: 0xC0);
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(bytes));
    }
 
    [Fact]
    public void ReadMetadata_TwelveBitJpeg_ThrowsNotSupportedException()
    {
        // A non-8-bit sample precision is rare but spec-legal (e.g. SOF1 extended sequential) -
        // the PDF path hardcodes /BitsPerComponent 8, so this must be rejected up front rather
        // than silently mismatching and rendering as corrupted colors.
        using var stream = new MemoryStream();
        stream.WriteByte(0xFF); stream.WriteByte(0xD8); // SOI
        stream.WriteByte(0xFF); stream.WriteByte(0xC0); // SOF0
        WriteBigEndianUInt16(stream, 17);
        stream.WriteByte(12); // sample precision
        WriteBigEndianUInt16(stream, 10);
        WriteBigEndianUInt16(stream, 10);
        stream.WriteByte(3);
        for (var i = 0; i < 3; i++)
            stream.Write(new byte[] { (byte)(i + 1), 0x11, 0 });
 
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(stream.ToArray()));
    }
 
    [Fact]
    public void ReadMetadata_JpegWithLeadingAppSegment_SkipsToSofMarker()
    {
        // A realistic JPEG has an APP0 (JFIF) segment before SOF0 - the scanner must skip over
        // segments it doesn't care about by their declared length, not assume SOF comes first.
        using var stream = new MemoryStream();
        stream.WriteByte(0xFF); stream.WriteByte(0xD8); // SOI
        stream.WriteByte(0xFF); stream.WriteByte(0xE0); // APP0
        WriteBigEndianUInt16(stream, 16); // segment length (including these 2 bytes)
        stream.Write(new byte[14]); // dummy APP0 payload
        stream.Write(BuildSofSegment(32, 24, 3, 0xC0));
 
        var metadata = OfficeImageReader.ReadMetadata(stream.ToArray());
 
        Assert.Equal(32, metadata.PixelWidth);
        Assert.Equal(24, metadata.PixelHeight);
    }
 
    [Fact]
    public void ReadMetadata_UnrecognizedBytes_ThrowsNotSupportedException()
    {
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(new byte[] { 1, 2, 3, 4 }));
    }
 
    [Fact]
    public void ReadMetadata_TruncatedPngSignatureOnly_ThrowsNotSupportedExceptionNotIndexOutOfRange()
    {
        // Just the 8-byte signature, with no IHDR payload at all - a naive offset read into this
        // would throw IndexOutOfRangeException instead of the package's usual NotSupportedException.
        var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(bytes));
    }
 
    [Fact]
    public void ReadMetadata_TruncatedJpegSofSegment_ThrowsNotSupportedExceptionNotIndexOutOfRange()
    {
        // SOI + an SOF0 marker whose declared segment is cut off before height/width/numComponents.
        var bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08 };
        Assert.Throws<NotSupportedException>(() => OfficeImageReader.ReadMetadata(bytes));
    }
 
    private static byte[] BuildPngHeader(int width, int height, byte bitDepth, byte colorType, byte interlace)
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }); // PNG signature
        WriteBigEndianUInt32(stream, 13); // IHDR chunk length
        stream.Write(System.Text.Encoding.ASCII.GetBytes("IHDR"));
        WriteBigEndianUInt32(stream, (uint)width);
        WriteBigEndianUInt32(stream, (uint)height);
        stream.WriteByte(bitDepth);
        stream.WriteByte(colorType);
        stream.WriteByte(0); // compression method
        stream.WriteByte(0); // filter method
        stream.WriteByte(interlace);
        return stream.ToArray();
    }
 
    private static byte[] BuildJpegHeader(int width, int height, byte numComponents, byte sofMarker)
    {
        using var stream = new MemoryStream();
        stream.WriteByte(0xFF); stream.WriteByte(0xD8); // SOI
        stream.Write(BuildSofSegment(width, height, numComponents, sofMarker));
        return stream.ToArray();
    }
 
    private static byte[] BuildSofSegment(int width, int height, byte numComponents, byte sofMarker)
    {
        using var stream = new MemoryStream();
        stream.WriteByte(0xFF); stream.WriteByte(sofMarker);
        WriteBigEndianUInt16(stream, (ushort)(8 + numComponents * 3)); // segment length incl. itself
        stream.WriteByte(8); // sample precision
        WriteBigEndianUInt16(stream, (ushort)height);
        WriteBigEndianUInt16(stream, (ushort)width);
        stream.WriteByte(numComponents);
        for (var i = 0; i < numComponents; i++)
            stream.Write(new byte[] { (byte)(i + 1), 0x11, 0 }); // id, sampling factors, quant table id
        return stream.ToArray();
    }
 
    private static void WriteBigEndianUInt32(Stream stream, uint value)
        => stream.Write(new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value });
 
    private static void WriteBigEndianUInt16(Stream stream, ushort value)
        => stream.Write(new[] { (byte)(value >> 8), (byte)value });
}