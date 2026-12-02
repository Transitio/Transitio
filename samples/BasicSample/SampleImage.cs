using System.IO.Compression;
using System.Text;
 
namespace BasicSample.OfficeFeatures;
 
// A tiny hand-rolled PNG encoder, used only to generate a demo image for this sample without
// taking on an external asset file or an image-library dependency - Transitio.Office itself
// never needs to encode images, only read them.
internal static class SampleImage
{
    /// <summary>A small translucent-edge blue circle on a transparent background, demonstrating
    /// PNG alpha support (including the PDF SMask path) end to end.</summary>
    internal static byte[] CreateLogoPng(int size = 64)
    {
        var raw = new byte[size * size * 4]; // RGBA
        var center = size / 2.0;
        var radius = size * 0.4;
 
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x + 0.5 - center;
                var dy = y + 0.5 - center;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                var offset = (y * size + x) * 4;
 
                raw[offset] = 0x2E;     // R
                raw[offset + 1] = 0x86; // G
                raw[offset + 2] = 0xAB; // B
                raw[offset + 3] = distance <= radius ? (byte)255 : (byte)0; // alpha
            }
        }
 
        return EncodePng(size, size, raw);
    }
 
    private static byte[] EncodePng(int width, int height, byte[] rgbaPixels)
    {
        const int channels = 4;
        var rowBytes = width * channels;
 
        using var filtered = new MemoryStream();
        for (var row = 0; row < height; row++)
        {
            filtered.WriteByte(0); // filter type None
            filtered.Write(rgbaPixels, row * rowBytes, rowBytes);
        }
 
        using var idat = new MemoryStream();
        using (var zlib = new ZLibStream(idat, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(filtered.ToArray());
 
        using var png = new MemoryStream();
        png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
 
        var ihdr = new byte[13];
        WriteBigEndianUInt32(ihdr, 0, (uint)width);
        WriteBigEndianUInt32(ihdr, 4, (uint)height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // color type: RGBA
        WriteChunk(png, "IHDR", ihdr);
        WriteChunk(png, "IDAT", idat.ToArray());
        WriteChunk(png, "IEND", Array.Empty<byte>());
 
        return png.ToArray();
    }
 
    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        var lengthBytes = new byte[4];
        WriteBigEndianUInt32(lengthBytes, 0, (uint)data.Length);
        stream.Write(lengthBytes);
        stream.Write(typeBytes);
        stream.Write(data);
 
        var crcInput = typeBytes.Concat(data).ToArray();
        var crcBytes = new byte[4];
        WriteBigEndianUInt32(crcBytes, 0, Crc32(crcInput));
        stream.Write(crcBytes);
    }
 
    private static void WriteBigEndianUInt32(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }
 
    private static readonly uint[] CrcTable = BuildCrcTable();
 
    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }
 
    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFF;
    }
}