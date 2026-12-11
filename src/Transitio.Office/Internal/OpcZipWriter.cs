using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// Shared by the Word and Excel writers - both formats are Open Packaging Conventions (OPC)
// ZIP archives of XML parts, so the "write this XDocument into this ZIP entry" plumbing is
// identical between them.
internal static class OpcZipWriter
{
    internal static void WriteXmlEntry(ZipArchive archive, string entryName, XDocument document)
    {
        // Every XML part - content, relationships, styles, document properties - goes through here,
        // so this is the one place to make sure no character XML can't hold reaches XmlWriter.
        OfficeXmlText.Sanitize(document);
 
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var entryStream = entry.Open();
        using var writer = XmlWriter.Create(entryStream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            OmitXmlDeclaration = false,
        });
        document.Save(writer);
    }
 
    internal static void WriteBinaryEntry(ZipArchive archive, string entryName, byte[] content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var entryStream = entry.Open();
        entryStream.Write(content, 0, content.Length);
    }
}