using System.IO.Compression;
 
namespace Transitio.Office;
 
internal static class ExcelPackageWriter
{
    internal static byte[] Write(IReadOnlyList<ExcelSheetBuilder> sheets)
    {
        // Images are deduplicated by content across the whole workbook - the same image used on
        // multiple sheets is embedded once and referenced repeatedly, same as Word.
        var distinctImages = new List<ExcelImage>();
        var globalImageIndexes = new Dictionary<byte[], int>(ByteArrayComparer.Instance);
        foreach (var image in sheets.SelectMany(s => s.Images))
        {
            if (globalImageIndexes.TryAdd(image.Bytes, distinctImages.Count + 1))
                distinctImages.Add(image);
        }
 
        var sheetIndexesWithDrawings = Enumerable.Range(0, sheets.Count)
            .Where(i => sheets[i].Images.Count > 0)
            .Select(i => i + 1)
            .ToList();
 
        // One registry for the whole workbook: styles.xml is workbook-wide, so a style used on two
        // sheets must resolve to the same cellXfs index.
        var styles = new ExcelStyleRegistry();
        var hasFormulas = sheets.Any(s => s.HasFormulas);
 
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            OpcZipWriter.WriteXmlEntry(archive, "[Content_Types].xml", ExcelContentTypesXmlFactory.Create(sheets.Count, sheetIndexesWithDrawings));
            OpcZipWriter.WriteXmlEntry(archive, "_rels/.rels", ExcelRootRelationshipsXmlFactory.Create());
            OpcZipWriter.WriteXmlEntry(archive, "xl/workbook.xml", ExcelWorkbookXmlFactory.Create(sheets.Select(s => s.Name).ToList(), hasFormulas));
            OpcZipWriter.WriteXmlEntry(archive, "xl/_rels/workbook.xml.rels", ExcelWorkbookRelationshipsXmlFactory.Create(sheets.Count));
 
            for (var i = 0; i < sheets.Count; i++)
            {
                var hasDrawing = sheets[i].Images.Count > 0;
                OpcZipWriter.WriteXmlEntry(archive, $"xl/worksheets/sheet{i + 1}.xml", ExcelWorksheetXmlFactory.Create(sheets[i], styles.GetStyleIndex, hasDrawing));
 
                if (hasDrawing)
                {
                    var sheetNumber = i + 1;
                    OpcZipWriter.WriteXmlEntry(archive, $"xl/worksheets/_rels/sheet{sheetNumber}.xml.rels", ExcelWorksheetRelationshipsXmlFactory.Create(sheetNumber));
                    OpcZipWriter.WriteXmlEntry(archive, $"xl/drawings/drawing{sheetNumber}.xml", ExcelDrawingXmlFactory.Create(sheets[i].Images));
                    OpcZipWriter.WriteXmlEntry(archive, $"xl/drawings/_rels/drawing{sheetNumber}.xml.rels", ExcelDrawingRelationshipsXmlFactory.Create(sheets[i].Images, globalImageIndexes));
                }
            }
 
            foreach (var image in distinctImages)
            {
                var extension = image.Format == OfficeImageFormat.Png ? "png" : "jpeg";
                OpcZipWriter.WriteBinaryEntry(archive, $"xl/media/image{globalImageIndexes[image.Bytes]}.{extension}", image.Bytes);
            }
 
            // Written last: every style is only known once all the worksheets have been generated.
            OpcZipWriter.WriteXmlEntry(archive, "xl/styles.xml", ExcelStylesXmlFactory.Create(styles));
        }
        return memory.ToArray();
    }
}