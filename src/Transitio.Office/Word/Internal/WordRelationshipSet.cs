namespace Transitio.Office;
 
internal sealed record WordRelationship(string Id, string Type, string Target, bool IsExternal);
 
internal sealed record WordMediaImage(string FileName, byte[] Bytes);
 
// Allocates ids for everything document.xml needs to point at - images, hyperlinks, and the
// numbering/header/footer parts - so they can't collide. Ids are handed out on request while the
// document body is being generated, and word/_rels/document.xml.rels is written from the result.
internal sealed class WordRelationshipSet
{
    internal const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    internal const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    internal const string NumberingType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering";
    internal const string HeaderType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/header";
    internal const string FooterType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer";
 
    private readonly List<WordRelationship> _relationships = new();
    private readonly List<WordMediaImage> _mediaImages = new();
    // The same image (by content) or URL used more than once is embedded/related once and
    // referenced repeatedly.
    private readonly Dictionary<byte[], string> _imageIds = new(ByteArrayComparer.Instance);
    private readonly Dictionary<string, string> _hyperlinkIds = new(StringComparer.Ordinal);
 
    internal IReadOnlyList<WordRelationship> Relationships => _relationships;
    internal IReadOnlyList<WordMediaImage> MediaImages => _mediaImages;
 
    internal string AddImage(WordImageBlock image)
    {
        if (_imageIds.TryGetValue(image.Bytes, out var existing))
            return existing;
 
        var extension = image.Format == OfficeImageFormat.Png ? "png" : "jpeg";
        var fileName = $"image{_mediaImages.Count + 1}.{extension}";
        _mediaImages.Add(new WordMediaImage(fileName, image.Bytes));
 
        var id = Add(ImageType, $"media/{fileName}", isExternal: false);
        _imageIds[image.Bytes] = id;
        return id;
    }
 
    internal string AddHyperlink(string url)
    {
        if (_hyperlinkIds.TryGetValue(url, out var existing))
            return existing;
 
        var id = Add(HyperlinkType, url, isExternal: true);
        _hyperlinkIds[url] = id;
        return id;
    }
 
    internal string AddPart(string type, string target) => Add(type, target, isExternal: false);
 
    private string Add(string type, string target, bool isExternal)
    {
        var id = $"rId{_relationships.Count + 1}";
        _relationships.Add(new WordRelationship(id, type, target, isExternal));
        return id;
    }
}