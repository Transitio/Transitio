using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using static Transitio.Office.Tests.PdfTestHelpers;
 
namespace Transitio.Office.Tests;
 
// Deterministic stress tests: the same seed always produces the same inputs, so any failure is
// reproducible. The point is not to check exact output but that awkward text - control characters,
// broken surrogates, XML metacharacters, newlines, enormous words, placeholder tokens - never
// crashes a builder with an unexpected exception or yields a structurally invalid file.
public class RandomizedInputTests
{
    private const int Iterations = 150;
 
    private static readonly string[] Fragments =
    {
        "word", "another", "x", " ", "  ", "\n", "\r\n", "\r", "\t", "\0", "\u000B", "\u001F", "&", "<", ">", "\"", "'",
        "]]>", "<!--", "(", ")", "\\", "\\(", "café", "中文", "😀", "{page}", "{pages}", "{",
        "", "", "", "https://example.com/a?b=1&c=2",
        new string('W', 80), new string('i', 200),
    };
 
    private static string RandomText(Random random, int maxFragments = 12)
    {
        var builder = new StringBuilder();
        for (var i = random.Next(0, maxFragments); i > 0; i--)
            builder.Append(Fragments[random.Next(Fragments.Length)]);
 
        // Lone surrogates can't be written as source literals in a table like the one above.
        if (random.Next(8) == 0)
            builder.Append((char)random.Next(0xD800, 0xE000));
        return builder.ToString();
    }
 
    [Fact]
    public void Word_RandomText_AlwaysBuildsAWellFormedPackage()
    {
        var random = new Random(20260101);
        for (var i = 0; i < Iterations; i++)
        {
            var builder = new WordDocumentBuilder().SetTitle(RandomText(random)).SetAuthor(RandomText(random));
 
            if (random.Next(2) == 0) builder.SetHeader(RandomText(random));
            if (random.Next(2) == 0) builder.SetFooter(f => f.AddRun(RandomText(random)).AddPageNumber().AddRun(RandomText(random)).AddPageCount());
 
            for (var block = random.Next(1, 6); block > 0; block--)
            {
                switch (random.Next(5))
                {
                    case 0: builder.AddParagraph(RandomText(random), o => o.SetBold().SetFontFamily("Calibri")); break;
                    case 1: builder.AddParagraph(p => p.AddRun(RandomText(random)).AddHyperlink(RandomText(random), "https://example.com/x?a=1&b=2")); break;
                    case 2: builder.AddBulletedList(RandomText(random), RandomText(random)); break;
                    case 3: builder.AddNumberedList(RandomText(random)); break;
                    default: builder.AddTable(2, t => t.AddRow(RandomText(random), RandomText(random))).AddPageBreak(); break;
                }
            }
 
            var bytes = builder.Build();
            AssertEveryXmlPartParses(bytes);
        }
    }
 
    [Fact]
    public void Excel_RandomText_AlwaysBuildsAWellFormedPackage()
    {
        var random = new Random(20260102);
        for (var i = 0; i < Iterations; i++)
        {
            var bytes = new ExcelWorkbookBuilder()
                .AddSheet("Sheet1", s =>
                {
                    for (var cell = random.Next(1, 10); cell > 0; cell--)
                    {
                        var row = random.Next(1, 20);
                        var column = random.Next(1, 10);
                        switch (random.Next(4))
                        {
                            case 0: s.SetCell(row, column, RandomText(random)); break;
                            case 1: s.SetFormula(row, column, "CONCAT(\"" + RandomText(random).Replace("\"", "") + "\")"); break;
                            case 2: s.SetStyle(row, column, st => st.SetBold().SetFill("FFFF00").SetBorders().SetWrapText()); break;
                            default: s.SetCell(row, column, new DateTime(1900, 1, 1).AddDays(random.Next(0, 80_000))); break;
                        }
                    }
                })
                .Build();
 
            AssertEveryXmlPartParses(bytes);
        }
    }
 
    [Fact]
    public void Pdf_RandomManualContent_AlwaysProducesAStructurallyValidFile()
    {
        var random = new Random(20260103);
        var valid = 0;
        for (var i = 0; i < Iterations; i++)
        {
            var builder = new PdfDocumentBuilder().AddPage(p =>
            {
                p.AddText(RandomText(random), 72, 700);
                p.AddLink("link", 72, 650, "https://example.com/?q=" + Uri.EscapeDataString(RandomText(random)));
                if (random.Next(2) == 0)
                {
                    p.AddTable(new PdfTableOptions
                    {
                        X = 72, Y = 600, AutoRowHeight = random.Next(2) == 0,
                        ColumnWidths = new double[] { 150, 150 },
                        Rows = new[] { new[] { RandomText(random, 6), RandomText(random, 6) } },
                    });
                }
            });
 
            if (random.Next(2) == 0) builder.SetHeader(RandomText(random, 4));
            if (random.Next(2) == 0) builder.SetFooter(RandomText(random, 4) + "{page}/{pages}", alignment: (PdfTextAlignment)random.Next(3));
 
            try
            {
                AssertValidPdf(Save(builder));
                valid++;
            }
            catch (InvalidOperationException)
            {
                // A table that doesn't fit the page is a documented, deliberate failure - nothing else is.
            }
        }
 
        Assert.True(valid > Iterations * 0.7, $"only {valid} of {Iterations} iterations produced a file - the test is not exercising much");
    }
 
    [Fact]
    public void Pdf_RandomFlowContent_AlwaysProducesAStructurallyValidFile()
    {
        var random = new Random(20260104);
        var valid = 0;
        for (var i = 0; i < Iterations; i++)
        {
            var builder = new PdfDocumentBuilder();
            try
            {
                builder.AddFlow(PdfPageSize.Letter, new PdfMargins(random.Next(20, 120)), flow =>
                {
                    for (var block = random.Next(1, 8); block > 0; block--)
                    {
                        switch (random.Next(5))
                        {
                            case 0:
                                flow.AddParagraph(RandomText(random, 40), new PdfTextStyle { FontSize = random.Next(6, 30) });
                                break;
                            case 1:
                                flow.AddSpacing(random.Next(0, 200));
                                break;
                            case 2:
                                flow.AddPageBreak();
                                break;
                            case 3:
                                var columns = random.Next(1, 4);
                                var rows = Enumerable.Range(0, random.Next(1, 40))
                                    .Select(_ => (IReadOnlyList<string>)Enumerable.Range(0, columns).Select(__ => RandomText(random, 5)).ToArray())
                                    .ToList();
                                flow.AddTable(new PdfFlowTableOptions
                                {
                                    ColumnWidths = Enumerable.Repeat(100.0, columns).ToArray(),
                                    Rows = rows,
                                    HeaderRows = random.Next(0, Math.Min(3, rows.Count + 1)),
                                });
                                break;
                            default:
                                flow.AddParagraph(new string('W', 80), spaceAfter: random.Next(0, 30));
                                break;
                        }
                    }
                });
 
                if (random.Next(2) == 0) builder.SetFooter("Page {page} of {pages}");
                AssertValidPdf(Save(builder));
                valid++;
            }
            catch (InvalidOperationException)
            {
                // Empty flow (no pages), or content taller than a page - both documented outcomes.
            }
        }
 
        Assert.True(valid > Iterations * 0.5, $"only {valid} of {Iterations} iterations produced a file - the test is not exercising much");
    }
 
    // --- helpers ----------------------------------------------------------------------------
 
    private static void AssertEveryXmlPartParses(byte[] packageBytes)
    {
        using var archive = new ZipArchive(new MemoryStream(packageBytes), ZipArchiveMode.Read);
        foreach (var entry in archive.Entries.Where(e => e.FullName.EndsWith(".xml") || e.FullName.EndsWith(".rels")))
        {
            using var stream = entry.Open();
            var document = XDocument.Load(stream); // throws if the part isn't well-formed XML
            Assert.NotNull(document.Root);
        }
    }
 
    private static void AssertValidPdf(byte[] pdf)
    {
        AssertStructurallyValid(pdf);
        Assert.All(ContentStreams(pdf), content => Assert.DoesNotContain('\0', content));
    }
}