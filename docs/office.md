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
 
> With hand-placed content, a paragraph or table that would run past the bottom of the page throws
> `InvalidOperationException` rather than silently clipping. Add a new page and continue there, or
> let [automatic pagination](#automatic-pagination) do it for you.
 
Each page's content stream is compressed with `/FlateDecode` (via the BCL's `ZLibStream` — still no
third-party dependency) to keep generated file sizes down. A very small content stream that wouldn't
actually benefit from compression is left uncompressed automatically.
 
`page.AddImage("logo.png", x, y, width, height)` places a PNG or JPEG image (a `byte[]`/`Stream`
overload is also available). JPEGs need no pixel decoding at all — the original bytes are embedded
directly via `/DCTDecode`. PNGs are decoded once so a transparent PNG gets a proper `/SMask` soft
mask in the PDF, rather than having its transparency silently dropped. If `width`/`height` aren't
given, the image's pixel dimensions are interpreted at 96 DPI.
 
### Automatic pagination
 
Placing everything by hand is precise but laborious for long documents. `AddFlow` lays content out
top to bottom inside the page margins and starts a new page whenever the next piece won't fit:
 
```csharp
new PdfDocumentBuilder()
    .AddFlow(flow =>
    {
        flow.AddParagraph("Annual report", new PdfTextStyle { Font = PdfStandardFont.HelveticaBold, FontSize = 22 });
        flow.AddParagraph(longText);              // wraps, and carries on across pages as needed
        flow.AddTable(new PdfFlowTableOptions
        {
            ColumnWidths = new double[] { 90, 250, 100 },
            Rows = rows,                          // rows continue onto the next page...
            HeaderRows = 1,                       // ...with the header row repeated on each one
        });
        flow.AddPageBreak();
        flow.AddImage("chart.png");               // scaled down (keeping proportions) if too big
    })
    .Save("report.pdf");
```
 
`AddFlow(PdfPageSize, PdfMargins, ...)` chooses the page size and margins (the default is Letter with
one-inch margins). Flowed content and hand-placed `AddPage` pages can be mixed in one document, and
pages are only created when content needs them. Tables break between rows, never inside one, and a
header always travels with at least one body row. A single row (plus its repeated header) taller than
a page, or a font too large for one line, throws `InvalidOperationException`.
 
### Headers, footers and page numbers
 
```csharp
builder
    .SetHeader("Quarterly report", alignment: PdfTextAlignment.Right)
    .SetFooter("Page {page} of {pages}");
```
 
The text is drawn on every page, 36 points in from the top/bottom edge and inset an inch from the
sides. `{page}` and `{pages}` become the page number and the total page count. The default style is
10-point Helvetica; pass a `PdfTextStyle` to change it.
 
### Links and auto-sized tables
 
`page.AddLink("Read the docs", x, y, "https://example.com")` draws underlined link-blue text with a
clickable area over it, and `page.AddLinkArea(x, y, width, height, url)` makes any rectangle (an image,
a table cell) clickable without drawing anything. Only `http`, `https` and `mailto` URLs are accepted.
 
Setting `AutoRowHeight = true` on a `PdfTableOptions` wraps each cell's text to its column and grows
every row to fit its tallest cell (`RowHeight` becomes the minimum). It's off by default, which keeps
the original fixed-height, single-line cells.
 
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
 
### Headers, footers, lists, links and page breaks
 
```csharp
new WordDocumentBuilder()
    .SetHeader("Service Agreement - Confidential", o => o.SetItalic().SetAlignment(WordParagraphAlignment.Right))
    .SetFooter(f => f
        .SetAlignment(WordParagraphAlignment.Center)
        .AddRun("Page ").AddPageNumber().AddRun(" of ").AddPageCount())
    .AddBulletedList("Deliver on time", "Keep information confidential")
    .AddNumberedList("Invoice issued", "Client reviews", "Payment due")   // each numbered list restarts at 1
    .AddParagraph(p => p.AddRun("See ").AddHyperlink("our site", "https://example.com"))
    .AddPageBreak()
    .AddParagraph("This starts on a new page.")
    .Save("contract.docx");
```
 
- **Header/footer**: one paragraph shown on every page. Page numbers are Word fields, so Word fills in
  the real values when it lays the page out. Hyperlinks aren't supported inside a header or footer
  (that throws `NotSupportedException`).
- **Lists**: `AddBulletedList` and `AddNumberedList` take the items directly; use `AddParagraph` between
  them for headings.
- **Hyperlinks**: shown blue and underlined unless you configure the run otherwise, and only `http`,
  `https` and `mailto` URLs are accepted.
 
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
 
### Dates
 
`SetCell(row, col, DateTime)` — and `DateTime`/`DateTimeOffset` values passed to `AddRow` — store a real
Excel date, shown as `yyyy-mm-dd` unless the cell is given another number format. Excel's date system
starts at 1900-01-01, so an earlier date throws `ArgumentOutOfRangeException` rather than writing a
number Excel would display wrongly.
 
### Formatting, layout and formulas
 
```csharp
.AddSheet("Report", sheet => sheet
    .AddRow("Item", "Price", "Shipped")
    .AddRow("Widget", 9.99, new DateTime(2026, 1, 15))
    .SetStyle("A1:C1", s => s.SetBold().SetFill("#DDEBF7").SetBorders().SetHorizontalAlignment(ExcelHorizontalAlignment.Center))
    .SetStyle("B2:B10", s => s.SetNumberFormat("#,##0.00"))
    .SetColumnWidth(1, 24)                 // in characters
    .SetRowHeight(1, 28)                   // in points
    .MergeCells("A12:C12")
    .FreezePanes(rows: 1, columns: 0)      // keep the header row visible while scrolling
    .SetFormula("B11", "SUM(B2:B10)"))
```
 
- **Styling** is separate from values, so it also works on empty cells. Calling `SetStyle` again on the
  same cell adds to its style rather than replacing it, which is how a whole-row style and a single-cell
  override combine. A range may cover at most 100,000 cells per call.
- **Merged ranges** must cover at least two cells and must not overlap.
- **Excel's own limits** are checked up front rather than producing a file Excel offers to "repair":
  32,767 characters per cell, 8,192 per formula, 255 per number-format string, and font sizes of 1–409.
- **Formulas** are stored without a result: Excel calculates them when the workbook is opened. Viewers
  that don't calculate (some mobile or web previewers) show formula cells as empty.
 
`sheet.AddImage("logo.png", row, column, widthPoints, heightPoints)` anchors a PNG or JPEG image's
top-left corner at the given 1-based cell (a `byte[]`/`Stream` overload is also available). If a
size isn't given, it defaults to the image's pixel dimensions at 96 DPI.
 
## Text
 
- **Newlines** (`\n`, `\r\n`) are line breaks: a real break in Word, and a hard line break in PDF
  paragraphs and table cells (a blank line keeps its height). In Excel a cell shows its line breaks once
  you also call `SetWrapText()` on it.
- **Characters a format can't hold** never make a build fail. PDF text is limited to Latin-1, so other
  characters appear as `?` and control characters (tab, NUL, ...) as a space. In Word and Excel,
  characters XML cannot represent (control characters, broken surrogate pairs) are replaced with a space
  or U+FFFD.
 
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
- **PDF**: embedded/custom fonts and non-WinAnsi (Unicode/CID) text, encryption, links inside flowed
  content (use `AddLink` on a hand-placed page), auto-sized table *columns*, text alignment other than
  left in flowed content, and non-RGB color spaces.
- **Word**: a table of contents, named styles and headings (`word/styles.xml` — all formatting here is
  inline), nested lists, hyperlinks inside headers/footers, different first-page/odd-even headers,
  section breaks, track changes/comments/bookmarks, and table cell merging.
- **Excel**: charts, conditional formatting, named ranges, data validation, per-side border styles
  and colors, and cached formula results.