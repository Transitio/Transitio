using System.IO.Compression;
 
namespace Transitio.Office;
 
// Wraps the BCL's ZLibStream (zlib-wrapped DEFLATE, available since .NET 6) to produce bytes
// matching the PDF spec's /FlateDecode filter format - no third-party compression dependency.
internal static class PdfFlateCompressor
{
    internal static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data, 0, data.Length);
        return output.ToArray();
    }
}