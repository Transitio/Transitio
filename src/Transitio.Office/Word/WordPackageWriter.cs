using System.IO.Compression;
 
namespace Transitio.Office;
 
internal static class WordPackageWriter
{
    internal static byte[] Write(
        IReadOnlyList<IWordBlock> blocks, WordPageSize pageSize, string? title, string? author,
        WordParagraphBlock? header, WordParagraphBlock? footer)
    {
        var relationships = new WordRelationshipSet();
 
        var lists = blocks.OfType<WordParagraphBlock>()
            .Where(paragraph => paragraph.List != null)
            .Select(paragraph => paragraph.List!)
            .Distinct()
            .OrderBy(list => list.ListId)
            .ToList();
        var hasNumbering = lists.Count > 0;
 
        if (hasNumbering)
            relationships.AddPart(WordRelationshipSet.NumberingType, "numbering.xml");
        var headerId = header != null ? relationships.AddPart(WordRelationshipSet.HeaderType, "header1.xml") : null;
        var footerId = footer != null ? relationships.AddPart(WordRelationshipSet.FooterType, "footer1.xml") : null;
 
        // Building the body is what registers images and hyperlinks, so it has to happen before
        // the relationships and media are written out below.
        var documentXml = WordDocumentXmlFactory.Create(blocks, pageSize, relationships, headerId, footerId);
 
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            OpcZipWriter.WriteXmlEntry(archive, "[Content_Types].xml",
                WordPackageParts.CreateContentTypes(hasNumbering, header != null, footer != null));
            OpcZipWriter.WriteXmlEntry(archive, "_rels/.rels", WordPackageParts.CreateRootRelationships());
            OpcZipWriter.WriteXmlEntry(archive, "docProps/core.xml", WordPackageParts.CreateCoreProperties(title, author, DateTime.UtcNow));
            OpcZipWriter.WriteXmlEntry(archive, "docProps/app.xml", WordPackageParts.CreateAppProperties());
            OpcZipWriter.WriteXmlEntry(archive, "word/document.xml", documentXml);
 
            if (relationships.Relationships.Count > 0)
                OpcZipWriter.WriteXmlEntry(archive, "word/_rels/document.xml.rels", WordPackageParts.CreateDocumentRelationships(relationships));
 
            foreach (var image in relationships.MediaImages)
                OpcZipWriter.WriteBinaryEntry(archive, $"word/media/{image.FileName}", image.Bytes);
 
            if (hasNumbering)
                OpcZipWriter.WriteXmlEntry(archive, "word/numbering.xml", WordNumberingXmlFactory.Create(lists));
            if (header != null)
                OpcZipWriter.WriteXmlEntry(archive, "word/header1.xml", WordHeaderFooterXmlFactory.CreateHeader(header));
            if (footer != null)
                OpcZipWriter.WriteXmlEntry(archive, "word/footer1.xml", WordHeaderFooterXmlFactory.CreateFooter(footer));
        }
        return memory.ToArray();
    }
}