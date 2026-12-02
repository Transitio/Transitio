# Office
 
[← Back to README](../README.md) · [Getting Started](getting-started.md)
 
`Transitio.Office` generates PDF, Word (`.docx`), and Excel (`.xlsx`) files from scratch, using
**only the .NET base class library** — no QuestPDF, no PdfSharp, no OpenXML SDK, no ClosedXML, no
third-party dependency of any kind. Word and Excel are hand-written Open Packaging Conventions
(ZIP + XML) packages built with `System.IO.Compression.ZipArchive` and `System.Xml.Linq`; PDF is a
hand-written byte-level object/cross-reference structure. This is a deliberate tradeoff: every
other option for generating these formats either costs money past a revenue threshold or pulls in
a dependency tree — `Transitio.Office` costs nothing and depends on nothing, for anyone, at any
scale.
 
```bash
dotnet add package Transitio.Office
```
 
This version is a **fluent builder API** — you construct documents in code. Loading an existing
template file and filling in placeholders is planned for a later release (see
[Not in this version](#not-in-this-version)).
 
## PDF
 
```csharp
using Transitio.Office;
 
new PdfDocumentBuilder()
    .AddPage(PdfPageSize.Letter, page =>
    {
        page.AddText("Invoice #1234", 72, 740, new PdfTextStyle { Font = PdfStandardFont.HelveticaBold, FontSize = 16 });
 
        page.AddParagraph(
            "Thank you for your business. Payment is due within 30 days of the invoice date.",
            72, 700, maxWidth: 400);
 
        page.AddTable(new PdfTableOptions
        {
            X = 72,
            Y = 650,
            ColumnWidths = new double[] { 300, 100 },
            Rows = new[]
            {
                new[] { "Item", "Price" },
                new[] { "Widget", "$9.99" },
            },
        });
    })
    .Save("invoice.pdf");
```
 
Coordinates are PDF-native: the origin is the page's **bottom-left** corner, and Y increases
upward. `AddParagraph` and `AddTable` return the Y coordinate immediately below what they drew, so
you can chain manual vertical layout without recomputing heights yourself. Text is measured with
real glyph widths (not a monospace guess) from the 12 non-symbol standard PDF fonts — Helvetica,
Times, and Courier, each in regular/bold/italic/bold-italic — so no font embedding is ever needed.
 
> A paragraph or table that would run past the bottom of the page throws
> `InvalidOperationException` rather than silently clipping or attempting to paginate. Add a new
> page and continue there instead — automatic pagination is planned for a later release.
 
Each page's content stream is compressed with `/FlateDecode` (via the BCL's `ZLibStream` — still no
third-party dependency) to keep generated file sizes down. A very small content stream that wouldn't
actually benefit from compression is left uncompressed automatically.
 
`page.AddImage("logo.png", x, y, width, height)` places a PNG or JPEG image (a `byte[]`/`Stream`
overload is also available). JPEGs need no pixel decoding at all — the original bytes are embedded
directly via `/DCTDecode`. PNGs are decoded once so a transparent PNG gets a proper `/SMask` soft
mask in the PDF, rather than having its transparency silently dropped. If `width`/`height` aren't
given, the image's pixel dimensions are interpreted at 96 DPI.
 
## Word
 
```csharp
using Transitio.Office;
 
new WordDocumentBuilder()
    .SetTitle("Contract")
    .AddParagraph("Service Agreement", o => o.SetBold().SetFontSize(18).SetAlignment(WordParagraphAlignment.Center))
    .AddParagraph(p => p
        .AddRun("This agreement is between ")
        .AddRun("Acme Corp", r => r.SetBold())
        .AddRun(" and the client."))
    .AddTable(2, t => t
        .AddRow("Term", "Value")
        .AddRow("Start date", "2026-01-01")
        .SetColumnWidths(150, 150))
    .Save("contract.docx");
```
 
`AddParagraph(string, ...)` covers the common case of one uniformly formatted paragraph.
`AddParagraph(Action<WordParagraphBuilder>)` is the escape hatch for mixing formatting within a
single paragraph (bold one word, not the rest).
 
`AddImage("logo.png", widthPoints, heightPoints)` adds a PNG or JPEG image as its own paragraph
(a `byte[]`/`Stream` overload is also available), embedding the original file unmodified — PNG
transparency is preserved automatically, since Word renders the file itself rather than
Transitio.Office re-encoding it. If a size isn't given, it defaults to the image's pixel dimensions
at 96 DPI.
 
## Excel
 
```csharp
using Transitio.Office;
 
new ExcelWorkbookBuilder()
    .AddSheet("Summary", sheet => sheet
        .AddRow("Name", "Count", "Active")
        .AddRow("Widgets", 42, true)
        .AddRow("Gadgets", 7, false))
    .AddSheet("Detail", sheet => sheet
        .SetCell("A1", "Detail sheet")
        .SetCell(2, 1, 3.14))
    .Save("report.xlsx");
```
 
Row and column indices are 1-based throughout (row 1 is Excel's row 1, column 1 is column "A"), and
cells can also be addressed with an A1-style string reference. `AddRow` appends at the next
sequential row, skipping a cell (leaving it blank) for any `null` value passed in.
 
> `DateTime`/`DateTimeOffset` cell values throw `NotSupportedException` in this version — see
> [Not in this version](#not-in-this-version).
 
`sheet.AddImage("logo.png", row, column, widthPoints, heightPoints)` anchors a PNG or JPEG image's
top-left corner at the given 1-based cell (a `byte[]`/`Stream` overload is also available). If a
size isn't given, it defaults to the image's pixel dimensions at 96 DPI.
 
## Images
 
PNG and JPEG are supported across all three formats — the two formats every Office/PDF generator
supports and that cover virtually all real-world usage. The same image added more than once (by
content, not reference) is embedded once and referenced repeatedly, so duplicates don't bloat file
size. A few less-common cases are intentionally out of scope for this version and throw
`NotSupportedException`:
 
- **PNG**: indexed/palette color, 16-bit depth, and interlaced (Adam7) images.
- **JPEG**: CMYK (4-component) images.
 
## Not in this version
 
The following are planned for later releases:
 
- **All formats**: template-based generation (load an existing `.pdf`/`.docx`/`.xlsx` and fill in
  placeholders, rather than building from scratch in code); GIF/BMP/TIFF/SVG image support.
- **PDF**: embedded/custom fonts, headers/footers/page numbers, hyperlinks/annotations, encryption,
  automatic pagination, auto-sized table columns/rows, non-RGB color spaces, and non-WinAnsi
  (Unicode/CID) text.
- **Word**: headers/footers, page numbers, a table of contents, numbered/bulleted lists, hyperlinks,
  section/page breaks beyond a new paragraph, named styles (`word/styles.xml` — all formatting in
  this version is inline), track changes/comments/bookmarks, and cell merging.
- **Excel**: dates (would require a minimal `xl/styles.xml` this version otherwise avoids
  entirely), formulas, cell styling (fonts, fills, borders, number formats), column widths/row
  heights, merged cells, charts, conditional formatting, frozen panes, and named ranges.
 