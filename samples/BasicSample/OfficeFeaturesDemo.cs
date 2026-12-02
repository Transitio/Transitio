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
        RunWordDemo(outputDir);
        RunExcelDemo(outputDir);
 
        Console.WriteLine($"Generated files in: {outputDir}");
        Console.WriteLine("(Open invoice.pdf / contract.docx / report.xlsx there to eyeball the real output.)");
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
            .Save(Path.Combine(outputDir, "contract.docx"));
 
        Console.WriteLine("Wrote contract.docx");
    }
 
    private static void RunExcelDemo(string outputDir)
    {
        Console.WriteLine("--- Excel ---");
 
        var logoPng = SampleImage.CreateLogoPng();
 
        new ExcelWorkbookBuilder()
            .AddSheet("Summary", sheet => sheet
                .AddRow("Name", "Count", "Active")
                .AddRow("Widgets", 42, true)
                .AddRow("Gadgets", 7, false)
                .AddImage(logoPng, row: 1, column: 5))
            .AddSheet("Detail", sheet => sheet
                .SetCell("A1", "Detail sheet")      // SetCell by A1-style string reference
                .SetCell(2, 1, 3.14)                // SetCell(row, col, double)
                .SetCell(3, 1, "Direct cell text")  // SetCell(row, col, string)
                .SetCell(4, 1, true)                // SetCell(row, col, bool)
                .SetCell(5, 1, (object)"Via the object overload"))
            .Save(Path.Combine(outputDir, "report.xlsx"));
 
        Console.WriteLine("Wrote report.xlsx");
 
        // DateTime/DateTimeOffset cell values are not supported in this version - rather than
        // silently misrendering, SetCell throws.
        try
        {
            new ExcelWorkbookBuilder().AddSheet("Bad", sheet => sheet.SetCell(1, 1, DateTime.Now));
        }
        catch (NotSupportedException ex)
        {
            Console.WriteLine($"DateTime guard: {ex.Message}");
        }
    }
}