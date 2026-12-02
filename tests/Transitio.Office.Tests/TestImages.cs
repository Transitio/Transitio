using System.IO.Compression;
using System.Text;
 
namespace Transitio.Office.Tests;
 
// Minimal valid-enough PNG/JPEG byte fixtures shared across the Word/Excel/PDF image tests - not
// real photographic images, just structurally correct enough to exercise Transitio.Office's own
// readers/decoders/passthrough logic.
internal static class TestImages
{
    internal static byte[] CreatePng(int width, int height, bool withAlpha)
    {
        var colorType = withAlpha ? (byte)6 : (byte)2; // RGBA or RGB
        var channels = withAlpha ? 4 : 3;
        var raw = new byte[width * height * channels];
        for (var i = 0; i < raw.Length; i++)
            raw[i] = (byte)(i % 256);
 
        return BuildPng(width, height, colorType, raw, filterType: 0);
    }
 
    internal static byte[] CreateMinimalJpeg(int width, int height, int numComponents = 3)
    {
        using var stream = new MemoryStream();
        stream.WriteByte(0xFF); stream.WriteByte(0xD8); // SOI
 
        stream.WriteByte(0xFF); stream.WriteByte(0xC0); // SOF0
        WriteBigEndianUInt16(stream, (ushort)(8 + numComponents * 3));
        stream.WriteByte(8); // sample precision
        WriteBigEndianUInt16(stream, (ushort)height);
        WriteBigEndianUInt16(stream, (ushort)width);
        stream.WriteByte((byte)numComponents);
        for (var i = 0; i < numComponents; i++)
            stream.Write(new byte[] { (byte)(i + 1), 0x11, 0 });
 
        stream.WriteByte(0xFF); stream.WriteByte(0xD9); // EOI
        return stream.ToArray();
    }
 
    internal static byte[] BuildPng(int width, int height, byte colorType, byte[] rawPixelBytes, byte filterType)
    {
        var channels = colorType switch { 0 => 1, 2 => 3, 4 => 2, 6 => 4, _ => throw new ArgumentOutOfRangeException(nameof(colorType)) };
        var rowBytes = width * channels;
 
        using var filtered = new MemoryStream();
        byte[]? previousRow = null;
        for (var row = 0; row < height; row++)
        {
            var currentRow = rawPixelBytes.AsSpan(row * rowBytes, rowBytes).ToArray();
            filtered.WriteByte(filterType);
            filtered.Write(ApplyFilter(filterType, currentRow, previousRow, channels));
            previousRow = currentRow;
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
        ihdr[9] = colorType;
        WriteChunk(png, "IHDR", ihdr);
        WriteChunk(png, "IDAT", idat.ToArray());
        WriteChunk(png, "IEND", Array.Empty<byte>());
 
        return png.ToArray();
    }
 
    private static byte[] ApplyFilter(byte filterType, byte[] raw, byte[]? previousRaw, int channels)
    {
        var result = new byte[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            byte a = i >= channels ? raw[i - channels] : (byte)0;
            byte b = previousRaw != null ? previousRaw[i] : (byte)0;
            byte c = previousRaw != null && i >= channels ? previousRaw[i - channels] : (byte)0;
 
            result[i] = filterType switch
            {
                0 => raw[i],
                1 => unchecked((byte)(raw[i] - a)),
                2 => unchecked((byte)(raw[i] - b)),
                3 => unchecked((byte)(raw[i] - (byte)((a + b) / 2))),
                4 => unchecked((byte)(raw[i] - Paeth(a, b, c))),
                _ => throw new ArgumentOutOfRangeException(nameof(filterType)),
            };
        }
        return result;
    }
 
    private static byte Paeth(byte a, byte b, byte c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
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
 
    private static void WriteBigEndianUInt16(Stream stream, ushort value)
        => stream.Write(new[] { (byte)(value >> 8), (byte)value });
 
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