using System.IO.Compression;
using System.Text;
 
namespace Transitio.Office;
 
internal sealed record PngDecodedImage(byte[] ColorSamples, byte[]? AlphaSamples, int Width, int Height, bool IsGrayscale);
 
// Used only by the PDF embedding path - decodes just enough of PNG (8-bit, non-interlaced,
// Grayscale/RGB/GrayAlpha/RGBA, per OfficeImageReader's validation) to re-encode fresh color and
// alpha sample buffers for PDF Image/SMask XObjects. Word and Excel embed the original PNG file
// unmodified and never need this.
internal static class PngPixelDecoder
{
    internal static PngDecodedImage Decode(byte[] bytes)
    {
        var width = (int)ReadUInt32BigEndian(bytes, 16);
        var height = (int)ReadUInt32BigEndian(bytes, 20);
        var colorType = bytes[25];
 
        var channels = colorType switch
        {
            0 => 1, // Grayscale
            2 => 3, // RGB
            4 => 2, // Grayscale + alpha
            6 => 4, // RGBA
            _ => throw new NotSupportedException($"PNG color type {colorType} is not supported."),
        };
        var hasAlpha = colorType is 4 or 6;
 
        var raw = Unfilter(Inflate(CollectIdatData(bytes)), width, height, channels);
 
        if (!hasAlpha)
            return new PngDecodedImage(raw, null, width, height, channels == 1);
 
        var colorChannels = channels - 1;
        var colorSamples = new byte[width * height * colorChannels];
        var alphaSamples = new byte[width * height];
        for (var pixel = 0; pixel < width * height; pixel++)
        {
            Array.Copy(raw, pixel * channels, colorSamples, pixel * colorChannels, colorChannels);
            alphaSamples[pixel] = raw[pixel * channels + colorChannels];
        }
 
        return new PngDecodedImage(colorSamples, alphaSamples, width, height, colorChannels == 1);
    }
 
    private static byte[] CollectIdatData(byte[] bytes)
    {
        using var idat = new MemoryStream();
        var pos = 8; // past the 8-byte PNG signature
        while (pos + 8 <= bytes.Length)
        {
            var length = (int)ReadUInt32BigEndian(bytes, pos);
            var type = Encoding.ASCII.GetString(bytes, pos + 4, 4);
            var dataStart = pos + 8;
 
            if (type == "IDAT")
                idat.Write(bytes, dataStart, length);
            else if (type == "IEND")
                break;
 
            pos = dataStart + length + 4; // skip chunk data + its trailing 4-byte CRC
        }
        return idat.ToArray();
    }
 
    private static byte[] Inflate(byte[] zlibData)
    {
        using var input = new MemoryStream(zlibData);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }
 
    // Reverses PNG's per-scanline predictive filtering (None/Sub/Up/Average/Paeth - the filter
    // type byte prefixing each scanline) to recover raw interleaved pixel samples.
    private static byte[] Unfilter(byte[] filtered, int width, int height, int channels)
    {
        var rowBytes = width * channels;
        var result = new byte[height * rowBytes];
        var srcPos = 0;
 
        for (var row = 0; row < height; row++)
        {
            var filterType = filtered[srcPos++];
            var rowStart = row * rowBytes;
            var prevRowStart = (row - 1) * rowBytes;
 
            for (var i = 0; i < rowBytes; i++)
            {
                var x = filtered[srcPos++];
                var a = i >= channels ? result[rowStart + i - channels] : (byte)0;
                var b = row > 0 ? result[prevRowStart + i] : (byte)0;
                var c = row > 0 && i >= channels ? result[prevRowStart + i - channels] : (byte)0;
 
                result[rowStart + i] = filterType switch
                {
                    0 => x,
                    1 => unchecked((byte)(x + a)),
                    2 => unchecked((byte)(x + b)),
                    3 => unchecked((byte)(x + (a + b) / 2)),
                    4 => unchecked((byte)(x + PaethPredictor(a, b, c))),
                    _ => throw new NotSupportedException($"PNG filter type {filterType} is not supported."),
                };
            }
        }
        return result;
    }
 
    private static byte PaethPredictor(byte a, byte b, byte c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }
 
    private static uint ReadUInt32BigEndian(byte[] bytes, int offset)
        => ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
}