using System.Globalization;
using System.Text;
 
namespace Transitio.Office;
 
// Orchestrates the full object graph (Catalog, Pages, Page+Contents per page, one Font object
// per distinct standard font used anywhere in the document) and the trailing xref/trailer.
internal static class PdfFileWriter
{
    internal static byte[] Write(IReadOnlyList<PdfPage> pages)
    {
        var writer = new PdfObjectWriter();
        writer.WriteHeader();
 
        var catalogId = writer.AllocateId();
        var pagesId = writer.AllocateId();
 
        var pageIds = new List<int>();
        var contentIds = new List<int>();
        foreach (var _ in pages)
        {
            pageIds.Add(writer.AllocateId());
            contentIds.Add(writer.AllocateId());
        }
 
        var allFonts = pages.SelectMany(p => p.FontsUsed).Distinct().ToList();
        var fontIds = new Dictionary<PdfStandardFont, int>();
        foreach (var font in allFonts)
            fontIds[font] = writer.AllocateId();
 
        var allImages = pages.SelectMany(p => p.ImagesUsed).Distinct(ByteArrayComparer.Instance).ToList();
        var imageIndexes = new Dictionary<byte[], int>(ByteArrayComparer.Instance);
        for (var i = 0; i < allImages.Count; i++)
            imageIndexes[allImages[i]] = i + 1;
 
        var imageObjectIds = new Dictionary<byte[], int>(ByteArrayComparer.Instance);
        var smaskObjectIds = new Dictionary<byte[], int>(ByteArrayComparer.Instance);
        foreach (var image in allImages)
        {
            imageObjectIds[image] = writer.AllocateId();
            var metadata = OfficeImageReader.ReadMetadata(image);
            if (metadata.Format == OfficeImageFormat.Png && metadata.HasAlpha)
                smaskObjectIds[image] = writer.AllocateId();
        }
 
        for (var i = 0; i < pages.Count; i++)
        {
            var contentText = PdfContentStreamWriter.Build(pages[i].Ops, imageIndexes);
            var contentBytes = Encoding.Latin1.GetBytes(contentText);
            var compressedBytes = PdfFlateCompressor.Compress(contentBytes);
 
            writer.BeginObject(contentIds[i]);
            // Tiny/already-dense content streams can end up larger once zlib's fixed overhead is
            // added - only use the compressed form when it's actually smaller.
            if (compressedBytes.Length < contentBytes.Length)
                writer.WriteStream(compressedBytes, "FlateDecode");
            else
                writer.WriteStream(contentBytes);
            writer.EndObject();
        }
 
        foreach (var font in allFonts)
        {
            writer.BeginObject(fontIds[font]);
            writer.WriteDictionary($"/Type /Font /Subtype /Type1 /BaseFont /{StandardFonts.BaseFontName(font)} /Encoding /WinAnsiEncoding");
            writer.EndObject();
        }
 
        foreach (var image in allImages)
        {
            var smaskObjectId = smaskObjectIds.TryGetValue(image, out var id) ? id : (int?)null;
            WriteImageObjects(writer, image, imageObjectIds[image], smaskObjectId);
        }
 
        // Every page must have a /Resources dict somewhere in its inheritance chain per the PDF
        // spec - emit an empty one rather than omitting the entry for a page that uses no fonts
        // or images (pure vector drawing), since neither the Page nor an ancestor provides a
        // fallback here.
        var resourcesClause = BuildResourcesClause(allFonts, fontIds, allImages, imageIndexes, imageObjectIds);
 
        for (var i = 0; i < pages.Count; i++)
        {
            var size = pages[i].Size;
            var mediaBox = $"[0 0 {PdfSyntax.FormatNumber(size.WidthPoints)} {PdfSyntax.FormatNumber(size.HeightPoints)}]";
 
            writer.BeginObject(pageIds[i]);
            writer.WriteDictionary(
                $"/Type /Page /Parent {pagesId} 0 R /MediaBox {mediaBox}{resourcesClause} /Contents {contentIds[i]} 0 R");
            writer.EndObject();
        }
 
        writer.BeginObject(pagesId);
        var kids = string.Join(" ", pageIds.Select(id => $"{id} 0 R"));
        writer.WriteDictionary($"/Type /Pages /Kids [{kids}] /Count {pages.Count.ToString(CultureInfo.InvariantCulture)}");
        writer.EndObject();
 
        writer.BeginObject(catalogId);
        writer.WriteDictionary($"/Type /Catalog /Pages {pagesId} 0 R");
        writer.EndObject();
 
        writer.WriteXrefAndTrailer(catalogId);
 
        return writer.ToArray();
    }
 
    private static string BuildResourcesClause(
        List<PdfStandardFont> allFonts, Dictionary<PdfStandardFont, int> fontIds,
        List<byte[]> allImages, Dictionary<byte[], int> imageIndexes, Dictionary<byte[], int> imageObjectIds)
    {
        var parts = new List<string>();
        if (allFonts.Count > 0)
            parts.Add($"/Font << {string.Join(" ", allFonts.Select(f => $"/{StandardFonts.BaseFontName(f)} {fontIds[f]} 0 R"))} >>");
        if (allImages.Count > 0)
            parts.Add($"/XObject << {string.Join(" ", allImages.Select(img => $"/Im{imageIndexes[img]} {imageObjectIds[img]} 0 R"))} >>");
 
        return parts.Count == 0 ? " /Resources << >>" : $" /Resources << {string.Join(" ", parts)} >>";
    }
 
    private static void WriteImageObjects(PdfObjectWriter writer, byte[] imageBytes, int objectId, int? smaskObjectId)
    {
        var metadata = OfficeImageReader.ReadMetadata(imageBytes);
        var colorSpace = metadata.IsGrayscale ? "/DeviceGray" : "/DeviceRGB";
 
        if (metadata.Format == OfficeImageFormat.Jpeg)
        {
            // JPEG needs no pixel decoding at all - the raw entropy-coded bytes are passed
            // straight through as a DCTDecode-filtered stream; the PDF viewer decodes them.
            writer.BeginObject(objectId);
            writer.WriteStream(
                $"/Type /XObject /Subtype /Image /Width {metadata.PixelWidth} /Height {metadata.PixelHeight} " +
                $"/ColorSpace {colorSpace} /BitsPerComponent 8 /Filter /DCTDecode",
                imageBytes);
            writer.EndObject();
            return;
        }
 
        // PNG is always fully decoded for PDF embedding (never passed through), so a separate
        // /SMask XObject can be built from its alpha channel when present.
        var decoded = PngPixelDecoder.Decode(imageBytes);
 
        if (smaskObjectId is { } maskId)
            WriteSampleImageObject(writer, maskId, metadata.PixelWidth, metadata.PixelHeight, "/DeviceGray", decoded.AlphaSamples!, extraDictClause: "");
 
        var smaskClause = smaskObjectId is { } id ? $" /SMask {id} 0 R" : "";
        WriteSampleImageObject(writer, objectId, metadata.PixelWidth, metadata.PixelHeight, colorSpace, decoded.ColorSamples, smaskClause);
    }
 
    // Writes a raw-sample (non-JPEG) image XObject, compressing with FlateDecode only when that's
    // actually smaller than the raw samples - a tiny image's data can end up bigger once zlib's
    // fixed overhead is added, same "don't bother if it doesn't help" discipline the page content
    // streams already follow.
    private static void WriteSampleImageObject(PdfObjectWriter writer, int objectId, int width, int height,
        string colorSpace, byte[] rawSamples, string extraDictClause)
    {
        var compressed = PdfFlateCompressor.Compress(rawSamples);
        var useCompression = compressed.Length < rawSamples.Length;
        var filterClause = useCompression ? " /Filter /FlateDecode" : "";
 
        writer.BeginObject(objectId);
        writer.WriteStream(
            $"/Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace {colorSpace} " +
            $"/BitsPerComponent 8{filterClause}{extraDictClause}",
            useCompression ? compressed : rawSamples);
        writer.EndObject();
    }
}