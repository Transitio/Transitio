using System.IO.Compression;
 
namespace Transitio.Office;
 
internal static class WordPackageWriter
{
    internal static byte[] Write(IReadOnlyList<IWordBlock> blocks, WordPageSize pageSize, string? title, string? author)
    {
        var distinctImages = DeduplicateImages(blocks.OfType<WordImageBlock>());
        var relationshipIds = new Dictionary<byte[], int>(ByteArrayComparer.Instance);
        for (var i = 0; i < distinctImages.Count; i++)
            relationshipIds[distinctImages[i].Bytes] = i + 1;
 
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            OpcZipWriter.WriteXmlEntry(archive, "[Content_Types].xml", WordPackageParts.CreateContentTypes());
            OpcZipWriter.WriteXmlEntry(archive, "_rels/.rels", WordPackageParts.CreateRootRelationships());
            OpcZipWriter.WriteXmlEntry(archive, "docProps/core.xml", WordPackageParts.CreateCoreProperties(title, author, DateTime.UtcNow));
            OpcZipWriter.WriteXmlEntry(archive, "docProps/app.xml", WordPackageParts.CreateAppProperties());
            OpcZipWriter.WriteXmlEntry(archive, "word/document.xml", WordDocumentXmlFactory.Create(blocks, pageSize, relationshipIds));
 
            if (distinctImages.Count > 0)
            {
                OpcZipWriter.WriteXmlEntry(archive, "word/_rels/document.xml.rels", WordPackageParts.CreateDocumentRelationships(distinctImages));
                for (var i = 0; i < distinctImages.Count; i++)
                {
                    var extension = distinctImages[i].Format == OfficeImageFormat.Png ? "png" : "jpeg";
                    OpcZipWriter.WriteBinaryEntry(archive, $"word/media/image{i + 1}.{extension}", distinctImages[i].Bytes);
                }
            }
        }
        return memory.ToArray();
    }
 
    private static List<WordImageBlock> DeduplicateImages(IEnumerable<WordImageBlock> images)
    {
        var seen = new HashSet<byte[]>(ByteArrayComparer.Instance);
        var distinct = new List<WordImageBlock>();
        foreach (var image in images)
        {
            if (seen.Add(image.Bytes))
                distinct.Add(image);
        }
        return distinct;
    }
}