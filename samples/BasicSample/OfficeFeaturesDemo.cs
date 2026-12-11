using Transitio.Office;
 
namespace BasicSample.OfficeFeatures;
 
// ============================================================================
// Transitio.Office feature demo: PDF, Word, and Excel generation from scratch
// (no third-party dependency of any kind).
// ============================================================================
public static class OfficeFeaturesDemo
{
    public static void Run()
    {
        Console.WriteLine("=== Transitio.Office features ===");
 
        var outputDir = Path.Combine(Path.GetTempPath(), "transitio-office-sample");
        Directory.CreateDirectory(outputDir);
 
        RunPdfDemo(outputDir);
        RunPdfFlowDemo(outputDir);
        RunWordDemo(outputDir);
        RunExcelDemo(outputDir);
 
        Console.WriteLine($"Generated files in: {outputDir}");
        Console.WriteLine("(Open invoice.pdf / handbook.pdf / contract.docx / report.xlsx there to eyeball the real output.)");
    }
 
    // Automatic pagination: no coordinates, content flows down the page and onto new ones.
    private static void RunPdfFlowDemo(string outputDir)
    {
        Console.WriteLine("--- PDF (automatic pagination) ---");
 
        var headingStyle = new PdfTextStyle { Font = PdfStandardFont.HelveticaBold, FontSize = 16 };
        const string filler =
            "Transitio.Office builds PDF, Word and Excel files using only the .NET base class library. " +
            "Text is measured with real glyph widths, so lines wrap where they should and paragraphs " +
            "continue onto the next page when the current one is full.";
 
        var priceRows = new List<IReadOnlyList<string>> { new[] { "SKU", "Description", "Price" } };
        priceRows.AddRange(Enumerable.Range(1, 70).Select(i =>
            (IReadOnlyList<string>)new[] { $"SKU-{i:000}", $"Catalogue item number {i}", $"${i * 3.5:0.00}" }));
 
        var path = Path.Combine(outputDir, "handbook.pdf");
        new PdfDocumentBuilder()
            // Explicit page size and margins (the AddFlow(configure) overload uses Letter with 72pt margins).
            .AddFlow(PdfPageSize.Letter, new PdfMargins(left: 72, top: 80, right: 72, bottom: 72), flow =>
            {
                flow.AddParagraph("Transitio.Office handbook", new PdfTextStyle { Font = PdfStandardFont.HelveticaBold, FontSize = 24 }, spaceAfter: 14);
                flow.AddImage(SampleImage.CreateLogoPng(), width: 60, height: 60); // images flow with the text
                flow.AddSpacing(18);                                               // extra vertical gap
 
                for (var section = 1; section <= 8; section++)
                {
                    flow.AddParagraph($"Section {section}", headingStyle, spaceAfter: 4);
                    flow.AddParagraph(filler + " " + filler);
                }
 
                flow.AddPageBreak();
                flow.AddParagraph("Price list", headingStyle, spaceAfter: 6);
 
                // 71 rows can't fit one page: the table continues onto the next, and the
                // header row (HeaderRows = 1) is repeated at the top of each continuation page.
                flow.AddTable(new PdfFlowTableOptions
                {
                    ColumnWidths = new double[] { 90, 250, 100 },
                    Rows = priceRows,
                    HeaderRows = 1,
                });
            })
            .SetHeader("Transitio.Office handbook", alignment: PdfTextAlignment.Right)
            .SetFooter("Page {page} of {pages}")
            .Save(path);
 
        var pageCount = System.Text.RegularExpressions.Regex.Match(
            System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path)), @"/Type /Pages /Kids \[[^\]]*\] /Count (\d+)").Groups[1].Value;
        Console.WriteLine($"Wrote handbook.pdf ({pageCount} pages, laid out automatically)");
    }
 
    private static void RunPdfDemo(string outputDir)
    {
        Console.WriteLine("--- PDF ---");
 
        var logoPng = SampleImage.CreateLogoPng();
 
        double tableBottom = 0;
        new PdfDocumentBuilder()
            // Page 1 (Letter): the realistic golden-path use case.
            .AddPage(PdfPageSize.Letter, page =>
            {
                page.AddImage(logoPng, 480, 720, 60, 60); // translucent-edge PNG -> exercises the SMask path
                page.AddText("Invoice #1234", 72, 740, new PdfTextStyle { Font = PdfStandardFont.HelveticaBold, FontSize = 16 });
 
                var afterParagraph = page.AddParagraph(
                    "Thank you for your business. Payment is due within 30 days of the invoice date.",
                    72, 700, maxWidth: 400);
 
                tableBottom = page.AddTable(new PdfTableOptions
                {
                    X = 72,
                    Y = afterParagraph - 20,
                    ColumnWidths = new double[] { 300, 100 },
                    Rows = new[]
                    {
                        new[] { "Item", "Price" },
                        new[] { "Widget", "$9.99" },
                    },
                });
 
                // AutoRowHeight: the long note wraps inside its cell and the row grows to fit it.
                var notesBottom = page.AddTable(new PdfTableOptions
                {
                    X = 72,
                    Y = tableBottom - 20,
                    AutoRowHeight = true,
                    ColumnWidths = new double[] { 80, 320 },
                    Rows = new[]
                    {
                        new[]
                        {
                            "Notes",
                            "Payment is due within 30 days. Late payments incur a 1.5% monthly fee; " +
                            "contact accounts@example.com with any questions about this invoice.",
                        },
                    },
                });
 
                page.AddLinkArea(480, 720, 60, 60, "https://github.com/Transitio/Transitio"); // the logo is clickable too
                page.AddLink("Read the Transitio docs", 72, notesBottom - 24, "https://github.com/Transitio/Transitio");
            })
            // Page 2 (A4): every standard font, plus custom text color.
            .AddPage(PdfPageSize.A4, page =>
            {
                var y = 800.0;
                foreach (var font in Enum.GetValues<PdfStandardFont>())
                {
                    page.AddText($"{font}: The quick brown fox jumps over the lazy dog", 40, y, new PdfTextStyle { Font = font, FontSize = 12 });
                    y -= 20;
                }
 
                page.AddText("Custom colored text", 40, y - 10, new PdfTextStyle { Color = PdfColor.FromRgb(200, 30, 30), FontSize = 14 });
            })
            // Page 3 (Letter): shapes - stroked/filled rectangles and a line.
            .AddPage(page =>
            {
                page.AddRectangle(72, 650, 150, 80, new PdfShapeStyle { StrokeColor = PdfColor.Black, LineWidth = 2 });
                page.AddRectangle(250, 650, 150, 80, new PdfShapeStyle
                {
                    StrokeColor = PdfColor.FromRgb(0, 100, 0),
                    FillColor = PdfColor.FromRgb(200, 255, 200),
                });
                page.AddLine(72, 600, 400, 600, new PdfShapeStyle { StrokeColor = PdfColor.FromRgb(0, 0, 200), LineWidth = 3 });
            })
            // Repeated on every page; {page} and {pages} become the page number and page count.
            .SetHeader("Transitio.Office sample")
            .SetFooter("Page {page} of {pages}")
            .Save(Path.Combine(outputDir, "invoice.pdf"));
 
        Console.WriteLine($"Wrote invoice.pdf (table bottom at y={tableBottom:0.##})");
 
        // A paragraph/table that would run past the bottom margin throws rather than silently
        // clipping or auto-paginating - this version doesn't auto-paginate.
        try
        {
            new PdfDocumentBuilder().AddPage(page =>
                page.AddParagraph(string.Join(" ", Enumerable.Repeat("overflow", 500)), 72, 50, 100));
        }
        catch (InvalidOperationException ex)
        {
            Console.WriteLine($"Overflow guard: {ex.Message}");
        }
    }
 
    private static void RunWordDemo(string outputDir)
    {
        Console.WriteLine("--- Word ---");
 
        var logoPng = SampleImage.CreateLogoPng();
 
        new WordDocumentBuilder()
            .SetTitle("Contract")
            .SetAuthor("Transitio.Office Sample")
            .SetPageSize(WordPageSize.A4) // exercising the API here; Letter is the default
            // Shown on every page. The footer's fields are filled in by Word: "Page 1 of 2", ...
            .SetHeader("Service Agreement - Confidential", o => o.SetItalic().SetAlignment(WordParagraphAlignment.Right))
            .SetFooter(f => f
                .SetAlignment(WordParagraphAlignment.Center)
                .AddRun("Page ").AddPageNumber().AddRun(" of ").AddPageCount())
            .AddImage(logoPng, widthPoints: 48, heightPoints: 48)
            .AddParagraph("Service Agreement", o => o.SetBold().SetFontSize(18).SetAlignment(WordParagraphAlignment.Center))
            .AddParagraph(p => p
                .AddRun("This agreement is between ")
                .AddRun("Acme Corp", r => r.SetBold())
                .AddRun(" and the client, effective ")
                .AddRun("2026-01-01", r => r.SetItalic().SetUnderline())
                .AddRun("."))
            .AddParagraph("This clause is justified, colored, spaced, and set in a custom font family.", o => o
                .SetAlignment(WordParagraphAlignment.Justify)
                .SetFontColor("#2E86AB")
                .SetFontFamily("Calibri")
                .SetSpacingBefore(12)
                .SetSpacingAfter(12))
            .AddTable(2, t => t
                .AddRow("Term", "Value")
                .AddRow("Start date", "2026-01-01")
                .SetColumnWidths(150, 150)
                .SetBorderWidth(2))
            .AddTable(3, t => t
                // Per-cell formatting via AddRow(Action<WordTableRowBuilder>), and no
                // SetColumnWidths call - exercises the evenly-distributed tblGrid fallback.
                .AddRow(r => r
                    .AddCell("Header A", o => o.SetBold())
                    .AddCell("Header B", o => o.SetBold())
                    .AddCell("Header C", o => o.SetBold()))
                .AddRow("a", "b", "c"))
            .AddParagraph("Obligations", o => o.SetBold().SetSpacingBefore(12))
            .AddBulletedList("Deliver the work on time", "Keep all project information confidential", "Give written notice of any delay")
            .AddParagraph("Payment steps", o => o.SetBold().SetSpacingBefore(12))
            .AddNumberedList("Invoice issued on completion", "Client reviews it within 10 days", "Payment due within 30 days")
            .AddParagraph(p => p
                .AddRun("Questions? See ")
                .AddHyperlink("the project page", "https://github.com/Transitio/Transitio")
                .AddRun(" or email ")
                .AddHyperlink("legal@example.com", "mailto:legal@example.com")
                .AddRun("."))
            .AddPageBreak()
            .AddParagraph("Schedule A", o => o.SetBold().SetFontSize(14))
            .AddParagraph("This page starts after an explicit page break.")
            .Save(Path.Combine(outputDir, "contract.docx"));
 
        Console.WriteLine("Wrote contract.docx");
    }
 
    private static void RunExcelDemo(string outputDir)
    {
        Console.WriteLine("--- Excel ---");
 
        var logoPng = SampleImage.CreateLogoPng();
 
        new ExcelWorkbookBuilder()
            .AddSheet("Summary", sheet => sheet
                .AddRow("Name", "Count", "Active", "Shipped")
                .AddRow("Widgets", 42, true, new DateTime(2026, 1, 15)) // dates are real Excel dates
                .AddRow("Gadgets", 7, false, new DateTime(2026, 2, 3))
                // Style the whole header row at once, size the columns, and keep it visible on scroll.
                .SetStyle("A1:D1", s => s.SetBold().SetFill("#DDEBF7").SetBorders().SetHorizontalAlignment(ExcelHorizontalAlignment.Center))
                .SetColumnWidth(1, 18)
                .SetColumnWidth(4, 14)
                .SetStyle("A2:A3", s => s.SetItalic().SetFontSize(12).SetFontColor("#C00000"))
                .SetRowHeight(1, 24)
                .FreezePanes(rows: 1, columns: 0)
                .AddImage(logoPng, row: 1, column: 6))
            .AddSheet("Detail", sheet => sheet
                .SetCell("A1", "Detail sheet")      // SetCell by A1-style string reference
                .SetCell(2, 1, 3.14)                // SetCell(row, col, double)
                .SetCell(3, 1, "Direct cell text")  // SetCell(row, col, string)
                .SetCell(4, 1, true)                // SetCell(row, col, bool)
                .SetCell(5, 1, (object)"Via the object overload")
                .SetCell(6, 1, new DateTime(2026, 12, 25))
                .SetCell(7, 1, new DateTimeOffset(2026, 12, 31, 9, 30, 0, TimeSpan.FromHours(5.5))) // DateTimeOffset keeps its local wall-clock time
                .SetCell(8, 1, "A long note that wraps inside its cell instead of spilling across the neighbouring columns")
                .SetStyle(8, 1, s => s.SetWrapText())
                .SetStyle(6, 1, s => s.SetNumberFormat("dddd, mmmm d, yyyy")) // an explicit format overrides the default yyyy-mm-dd
                // Formulas are calculated by Excel when the file is opened.
                .SetCell("B2", 10)
                .SetCell("B3", 20.5)
                .SetFormula("B4", "SUM(B2:B3)")
                .SetStyle("B2:B4", s => s.SetNumberFormat("#,##0.00"))
                .SetStyle("B4", s => s.SetBold())
                .SetColumnWidth(1, 28)
                .MergeCells("D1:F1")
                .SetCell("D1", "Merged title")
                .SetStyle("D1", s => s.SetBold().SetHorizontalAlignment(ExcelHorizontalAlignment.Center)))
            .Save(Path.Combine(outputDir, "report.xlsx"));
 
        Console.WriteLine("Wrote report.xlsx");
 
        // Excel's date system starts at 1900-01-01 - an earlier date can't be stored, so SetCell throws
        // rather than writing a number Excel would display wrongly.
        try
        {
            new ExcelWorkbookBuilder().AddSheet("Bad", sheet => sheet.SetCell(1, 1, new DateTime(1850, 1, 1)));
        }
        catch (ArgumentOutOfRangeException ex)
        {
            Console.WriteLine($"Date guard: {ex.Message.Split('\n')[0].Trim()}");
        }
    }
}