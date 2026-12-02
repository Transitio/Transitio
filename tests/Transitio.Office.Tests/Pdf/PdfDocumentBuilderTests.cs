using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
 
namespace Transitio.Office.Tests;
 
public class PdfDocumentBuilderTests
{
    // --- Raw byte/string content assertions ---------------------------------------------
 
    [Fact]
    public void Save_SinglePageWithText_EmitsExpectedContentStreamOperators()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddText("Hello", 72, 720))
            .Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
 
        Assert.Contains("%PDF-1.7", pdf);
        Assert.Contains("/Type /Catalog", pdf);
        Assert.Contains("/Type /Pages", pdf);
        Assert.Contains("/BaseFont /Helvetica", pdf);
        Assert.Contains("BT\n/Helvetica 12 Tf\n72 720 Td\n(Hello) Tj\nET", DecodeContentStream(bytes));
        Assert.Contains("\nxref\n", pdf);
        Assert.Contains("trailer\n<< /Size", pdf);
        Assert.EndsWith("%%EOF", pdf.TrimEnd('\n', '\r'));
    }
 
    [Fact]
    public void Save_TextWithParentheses_EscapesLiteralStringDelimiters()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddText("a(b)c", 10, 10))
            .Save(stream);
 
        Assert.Contains(@"(a\(b\)c) Tj", DecodeContentStream(stream.ToArray()));
    }
 
    [Fact]
    public void Save_Document_ContentStreamIsFlateCompressed()
    {
        // Enough repeated text to guarantee compression actually wins over the raw bytes.
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p =>
            {
                for (var i = 0; i < 50; i++)
                    p.AddText("The quick brown fox jumps over the lazy dog.", 72, 720 - i * 10);
            })
            .Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
 
        Assert.Contains("/Filter /FlateDecode", pdf);
        Assert.Contains("(The quick brown fox jumps over the lazy dog.) Tj", DecodeContentStream(bytes));
    }
 
    [Fact]
    public void Save_Document_CompressedOutputIsSmallerThanUncompressedEquivalent()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p =>
            {
                for (var i = 0; i < 50; i++)
                    p.AddText("The quick brown fox jumps over the lazy dog.", 72, 720 - i * 10);
            })
            .Save(stream);
 
        var bytes = stream.ToArray();
        var uncompressedContentLength = DecodeContentStream(bytes).Length;
 
        Assert.True(bytes.Length < uncompressedContentLength,
            "Compressed PDF should be smaller than its own uncompressed content-stream length alone.");
    }
 
    [Fact]
    public void Save_Document_TinyContentStream_FallsBackToUncompressedWithoutFilter()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddText("Hi", 10, 10))
            .Save(stream);
 
        var pdf = Encoding.Latin1.GetString(stream.ToArray());
        Assert.DoesNotContain("/Filter /FlateDecode", pdf);
    }
 
    // --- Structural self-consistency (no real PDF parser available) --------------------
 
    [Fact]
    public void Save_MultiPageDocument_XrefOffsetsPointToCorrectObjectStart()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddText("Page 1", 72, 720))
            .AddPage(p => p.AddText("Page 2", 72, 720))
            .Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
 
        var xrefStart = pdf.IndexOf("\nxref\n", StringComparison.Ordinal) + 1;
        var xrefSection = pdf.Substring(xrefStart, pdf.IndexOf("trailer", xrefStart, StringComparison.Ordinal) - xrefStart);
        var entryLines = xrefSection.Split('\n').Skip(2).Where(l => l.Length > 0).ToList(); // skip "xref" and "0 N" header
 
        foreach (var line in entryLines)
        {
            if (line.EndsWith(" f ") || line.Contains("65535"))
                continue; // the free-list head entry has no real object to check
 
            var offset = long.Parse(line.Substring(0, 10));
            var atOffset = pdf.Substring((int)offset, Math.Min(20, pdf.Length - (int)offset));
            Assert.Matches(new Regex(@"^\d+ 0 obj"), atOffset);
        }
    }
 
    [Fact]
    public void Save_Document_LengthMatchesContentStreamByteCount()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddText("Hello", 72, 720))
            .Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        var match = Regex.Match(pdf, @"<< /Length (\d+)(?: /Filter /FlateDecode)? >>\nstream\n");
        Assert.True(match.Success);
 
        // Slice by the declared /Length (as a real PDF consumer would), rather than searching the
        // bytes for the literal text "endstream" - that text search is unsafe once the stream can
        // contain arbitrary compressed binary data that might coincidentally contain that sequence.
        var declaredLength = int.Parse(match.Groups[1].Value);
        var streamStart = match.Index + match.Length;
        var afterStream = Encoding.Latin1.GetString(bytes, streamStart + declaredLength, 10);
 
        Assert.StartsWith("\nendstream", afterStream);
    }
 
    [Fact]
    public void Save_Document_TrailerSizeMatchesObjectCount()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddText("Hello", 72, 720))
            .Save(stream);
 
        var pdf = Encoding.Latin1.GetString(stream.ToArray());
        var objectCount = Regex.Matches(pdf, @"\d+ 0 obj").Count;
        var sizeMatch = Regex.Match(pdf, @"/Size (\d+)");
 
        Assert.True(sizeMatch.Success);
        // /Size counts object 0 (the free-list head) too, so it's objectCount + 1.
        Assert.Equal(objectCount + 1, int.Parse(sizeMatch.Groups[1].Value));
    }
 
    [Fact]
    public void Save_Document_EveryFontReferencedInContentStreamIsDeclaredInResources()
    {
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p
                .AddText("Hello", 72, 720, new PdfTextStyle { Font = PdfStandardFont.Helvetica })
                .AddText("World", 72, 700, new PdfTextStyle { Font = PdfStandardFont.TimesBold }))
            .Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        var referencedFonts = Regex.Matches(DecodeContentStream(bytes), @"/(\S+) \d+(?:\.\d+)? Tf")
            .Select(m => m.Groups[1].Value).Distinct().ToList();
 
        Assert.Equal(new[] { "Helvetica", "Times-Bold" }, referencedFonts.OrderBy(f => f));
 
        var resourcesMatch = Regex.Match(pdf, @"/Resources << /Font << (.*?) >> >>");
        Assert.True(resourcesMatch.Success);
        foreach (var font in referencedFonts)
            Assert.Contains($"/{font} ", resourcesMatch.Groups[1].Value);
    }
 
    [Fact]
    public void Save_PageWithNoText_StillEmitsAnEmptyResourcesDict()
    {
        // A page that only draws shapes (no AddText) uses no fonts - it must still declare
        // /Resources << >> somewhere in its chain, since the PDF spec requires one and neither
        // the Page nor an ancestor provides a fallback here.
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddRectangle(10, 10, 50, 50))
            .Save(stream);
 
        var pdf = Encoding.Latin1.GetString(stream.ToArray());
        Assert.Contains("/Resources << >>", pdf);
    }
 
    // --- Public API behavior -------------------------------------------------------------
 
    [Fact]
    public void Build_NoPages_ThrowsInvalidOperationException()
        => Assert.Throws<InvalidOperationException>(() => new PdfDocumentBuilder().Build());
 
    [Fact]
    public void AddParagraph_WrapsAndReturnsYBelowLastLine()
    {
        double? returnedY = null;
        new PdfDocumentBuilder().AddPage(p =>
        {
            returnedY = p.AddParagraph("one two three four five six seven eight nine ten", 72, 700, 100);
        });
 
        Assert.NotNull(returnedY);
        Assert.True(returnedY < 700);
    }
 
    [Fact]
    public void AddParagraph_WouldOverflowPage_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new PdfDocumentBuilder().AddPage(p =>
                p.AddParagraph(string.Join(" ", Enumerable.Repeat("word", 500)), 72, 10, 100)));
    }
 
    [Fact]
    public void AddTable_RowCellCountMismatch_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            new PdfDocumentBuilder().AddPage(p => p.AddTable(new PdfTableOptions
            {
                X = 72,
                Y = 700,
                ColumnWidths = new double[] { 100, 100 },
                Rows = new[] { new[] { "only one cell" } },
            })));
    }
 
    [Fact]
    public void AddTable_WouldOverflowPage_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new PdfDocumentBuilder().AddPage(p => p.AddTable(new PdfTableOptions
            {
                X = 72,
                Y = 10,
                RowHeight = 20,
                ColumnWidths = new double[] { 100 },
                Rows = Enumerable.Range(0, 5).Select(_ => (IReadOnlyList<string>)new[] { "x" }).ToList(),
            })));
    }
 
    [Fact]
    public void Save_ToFilePath_WritesReadableFile()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.pdf");
        try
        {
            new PdfDocumentBuilder().AddPage(p => p.AddText("Hello", 72, 720)).Save(tempPath);
 
            var bytes = File.ReadAllBytes(tempPath);
            Assert.StartsWith("%PDF-1.7", Encoding.Latin1.GetString(bytes[..8]));
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
 
    [Fact]
    public void Save_ToFilePath_WhenBuildFails_LeavesExistingFileUntouched()
    {
        // A zero-page document makes Build() throw. The destination must not be truncated first -
        // Word/Excel build before touching the file, and a failed save shouldn't destroy a good one.
        var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.pdf");
        try
        {
            var original = new byte[] { 1, 2, 3, 4, 5 };
            File.WriteAllBytes(tempPath, original);
 
            Assert.Throws<InvalidOperationException>(() => new PdfDocumentBuilder().Save(tempPath));
 
            Assert.Equal(original, File.ReadAllBytes(tempPath));
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
 
    [Fact]
    public async Task SaveAsync_ToStream_DoesNotCloseStream()
    {
        using var stream = new MemoryStream();
        await new PdfDocumentBuilder().AddPage(p => p.AddText("Hello", 72, 720)).SaveAsync(stream);
 
        Assert.True(stream.CanRead);
        Assert.True(stream.Length > 0);
    }
 
    // --- Images -----------------------------------------------------------------------------
 
    [Fact]
    public void AddImage_Jpeg_EmbedsRawBytesViaDctDecodePassthrough()
    {
        var jpeg = TestImages.CreateMinimalJpeg(10, 5, numComponents: 3);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(jpeg, 10, 10)).Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Subtype /Image", pdf);
        Assert.Contains("/Filter /DCTDecode", pdf);
        Assert.Contains("/ColorSpace /DeviceRGB", pdf);
 
        var imageObjectId = FindObjectIdsContaining(bytes, "/Subtype /Image").Single();
        var (_, content) = ExtractStreamByObjectId(bytes, imageObjectId);
        Assert.Equal(jpeg, content);
    }
 
    [Fact]
    public void AddImage_JpegGrayscale_UsesDeviceGrayColorSpace()
    {
        var jpeg = TestImages.CreateMinimalJpeg(10, 5, numComponents: 1);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(jpeg, 10, 10)).Save(stream);
 
        Assert.Contains("/ColorSpace /DeviceGray", Encoding.Latin1.GetString(stream.ToArray()));
    }
 
    [Fact]
    public void AddImage_PngWithoutAlpha_EmitsFlateDecodeXObjectWithoutSMask()
    {
        // Large enough (and varied enough) for FlateDecode to actually win over raw samples -
        // mirrors why the content-stream compression tests also avoid tiny fixtures.
        var png = TestImages.CreatePng(20, 20, withAlpha: false);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(png, 10, 10)).Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Filter /FlateDecode", pdf);
        Assert.Contains("/ColorSpace /DeviceRGB", pdf);
        Assert.DoesNotContain("/SMask", pdf);
 
        var imageObjectId = FindObjectIdsContaining(bytes, "/Subtype /Image").Single();
        var (dict, content) = ExtractStreamByObjectId(bytes, imageObjectId);
 
        var expectedRaw = new byte[20 * 20 * 3];
        for (var i = 0; i < expectedRaw.Length; i++)
            expectedRaw[i] = (byte)(i % 256);
 
        Assert.Equal(expectedRaw, dict.Contains("/Filter /FlateDecode") ? Inflate(content) : content);
    }
 
    [Fact]
    public void AddImage_PngWithAlpha_EmitsSeparateSMaskXObject()
    {
        var png = TestImages.CreatePng(20, 20, withAlpha: true);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(png, 10, 10)).Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        var smaskMatch = Regex.Match(pdf, @"/SMask (\d+) 0 R");
        Assert.True(smaskMatch.Success);
 
        var smaskId = int.Parse(smaskMatch.Groups[1].Value);
        var (smaskDict, alphaContent) = ExtractStreamByObjectId(bytes, smaskId);
        Assert.Contains("/ColorSpace /DeviceGray", smaskDict);
        Assert.Contains("/Filter /FlateDecode", smaskDict); // 20x20 is large enough for this to win
 
        var expectedRaw = new byte[20 * 20 * 4];
        for (var i = 0; i < expectedRaw.Length; i++)
            expectedRaw[i] = (byte)(i % 256);
        var expectedAlpha = Enumerable.Range(0, 20 * 20).Select(p => expectedRaw[p * 4 + 3]).ToArray();
 
        Assert.Equal(expectedAlpha, Inflate(alphaContent));
    }
 
    [Fact]
    public void AddImage_TinyPng_FallsBackToUncompressedXObjectWithoutFilter()
    {
        // Mirrors the content-stream tiny-data fallback: zlib's fixed overhead can make a tiny
        // image's "compressed" form bigger than its raw samples, so the XObject must skip
        // /Filter entirely rather than always declaring FlateDecode regardless.
        var png = TestImages.CreatePng(2, 2, withAlpha: false);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(png, 10, 10)).Save(stream);
 
        var bytes = stream.ToArray();
        var imageObjectId = FindObjectIdsContaining(bytes, "/Subtype /Image").Single();
        var (dict, content) = ExtractStreamByObjectId(bytes, imageObjectId);
 
        Assert.DoesNotContain("/Filter", dict);
 
        var expectedRaw = new byte[2 * 2 * 3];
        for (var i = 0; i < expectedRaw.Length; i++)
            expectedRaw[i] = (byte)(i % 256);
        Assert.Equal(expectedRaw, content);
    }
 
    [Fact]
    public void AddImage_TinyPngWithAlpha_BothColorAndSMaskFallBackToUncompressed()
    {
        // The SMask path shares WriteSampleImageObject with the color path - confirm the
        // compression-fallback decision is made independently and correctly for both streams
        // when neither benefits from FlateDecode.
        var png = TestImages.CreatePng(2, 2, withAlpha: true);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(png, 10, 10)).Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        var smaskMatch = Regex.Match(pdf, @"/SMask (\d+) 0 R");
        Assert.True(smaskMatch.Success);
 
        var colorObjectId = FindObjectIdsContaining(bytes, "/Subtype /Image")
            .Single(id => id != int.Parse(smaskMatch.Groups[1].Value));
        var (colorDict, colorContent) = ExtractStreamByObjectId(bytes, colorObjectId);
        var (smaskDict, smaskContent) = ExtractStreamByObjectId(bytes, int.Parse(smaskMatch.Groups[1].Value));
 
        Assert.DoesNotContain("/Filter", colorDict);
        Assert.DoesNotContain("/Filter", smaskDict);
 
        var expectedRaw = new byte[2 * 2 * 4];
        for (var i = 0; i < expectedRaw.Length; i++)
            expectedRaw[i] = (byte)(i % 256);
        var expectedColor = Enumerable.Range(0, 4).SelectMany(p => new[] { expectedRaw[p * 4], expectedRaw[p * 4 + 1], expectedRaw[p * 4 + 2] }).ToArray();
        var expectedAlpha = Enumerable.Range(0, 4).Select(p => expectedRaw[p * 4 + 3]).ToArray();
 
        Assert.Equal(expectedColor, colorContent);
        Assert.Equal(expectedAlpha, smaskContent);
    }
 
    [Fact]
    public void AddImage_TwoDifferentImagesOnlyOneWithAlpha_SMaskAttachesToCorrectImage()
    {
        // Two distinct images (different content, so NOT deduplicated) where only one has
        // alpha - confirms smaskObjectIds (keyed by content) doesn't cross-wire the SMask onto
        // the wrong image's color XObject.
        var opaque = TestImages.CreatePng(20, 20, withAlpha: false);
        var translucent = TestImages.CreatePng(20, 20, withAlpha: true);
 
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddImage(opaque, 0, 0).AddImage(translucent, 100, 100))
            .Save(stream);
 
        var bytes = stream.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
 
        // Exactly one SMask reference in the whole file, and it must live on the RGBA image's
        // color object, not the opaque one's.
        var smaskMatches = Regex.Matches(pdf, @"(\d+) 0 obj\n(<<.*?>>)\nstream\n", RegexOptions.Singleline)
            .Where(m => m.Groups[2].Value.Contains("/Subtype /Image") && !m.Groups[2].Value.Contains("/DeviceGray"))
            .ToList();
        Assert.Equal(2, smaskMatches.Count); // one opaque RGB color object, one RGBA color object
 
        var withSmask = smaskMatches.Where(m => m.Groups[2].Value.Contains("/SMask")).ToList();
        var withoutSmask = smaskMatches.Where(m => !m.Groups[2].Value.Contains("/SMask")).ToList();
        Assert.Single(withSmask);
        Assert.Single(withoutSmask);
    }
 
    [Fact]
    public void AddImage_NoWidthOrHeightGiven_DefaultsSizeFromPixelDimensionsAt96Dpi()
    {
        var png = TestImages.CreatePng(96, 192, withAlpha: false); // 1in x 2in -> 72pt x 144pt
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(png, 10, 20)).Save(stream);
 
        Assert.Contains("72 0 0 144 10 20 cm", DecodeContentStream(stream.ToArray()));
    }
 
    [Fact]
    public void AddImage_ExplicitSize_OverridesNaturalPixelSize()
    {
        var png = TestImages.CreatePng(96, 96, withAlpha: false);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder().AddPage(p => p.AddImage(png, 5, 5, width: 50, height: 25)).Save(stream);
 
        Assert.Contains("50 0 0 25 5 5 cm", DecodeContentStream(stream.ToArray()));
    }
 
    [Fact]
    public void AddImage_SameBytesAddedTwice_EmbedsOnlyOneXObject()
    {
        var png = TestImages.CreatePng(2, 2, withAlpha: false);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddImage(png, 0, 0).AddImage(png, 50, 50))
            .Save(stream);
 
        var bytes = stream.ToArray();
        Assert.Single(FindObjectIdsContaining(bytes, "/Subtype /Image"));
        Assert.Equal(2, Regex.Matches(DecodeContentStream(bytes), " Do\n").Count);
    }
 
    [Fact]
    public void AddImage_SameBytesOnTwoDifferentPages_EmbedsOnlyOneXObject()
    {
        var png = TestImages.CreatePng(2, 2, withAlpha: false);
        using var stream = new MemoryStream();
        new PdfDocumentBuilder()
            .AddPage(p => p.AddImage(png, 0, 0))
            .AddPage(p => p.AddImage(png, 0, 0))
            .Save(stream);
 
        Assert.Single(FindObjectIdsContaining(stream.ToArray(), "/Subtype /Image"));
    }
 
    [Fact]
    public void AddImage_UnrecognizedBytes_ThrowsNotSupportedException()
    {
        Assert.Throws<NotSupportedException>(() =>
            new PdfDocumentBuilder().AddPage(p => p.AddImage(new byte[] { 1, 2, 3 }, 0, 0)));
    }
 
    [Fact]
    public void AddImage_CallerMutatesArrayAfterAdding_BuildIsUnaffected()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var builder = new PdfDocumentBuilder().AddPage(p => p.AddImage(png, 0, 0));
 
        // Corrupt the caller's own copy after handing it to the builder - if AddImage stored
        // the reference rather than a defensive copy, Build() would embed this corrupted data.
        for (var i = 0; i < png.Length; i++)
            png[i] = 0;
 
        using var stream = new MemoryStream();
        builder.Save(stream);
 
        var bytes = stream.ToArray();
        var imageObjectId = FindObjectIdsContaining(bytes, "/Subtype /Image").Single();
        var (dict, content) = ExtractStreamByObjectId(bytes, imageObjectId);
        var actual = dict.Contains("/Filter /FlateDecode") ? Inflate(content) : content;
 
        var expectedRaw = new byte[4 * 4 * 3];
        for (var i = 0; i < expectedRaw.Length; i++)
            expectedRaw[i] = (byte)(i % 256);
 
        Assert.Equal(expectedRaw, actual);
    }
 
    // --- Helpers --------------------------------------------------------------------------
 
    private static byte[] ExtractContentStreamBytes(byte[] pdfBytes, out bool isFlateCompressed)
    {
        var pdf = Encoding.Latin1.GetString(pdfBytes);
        var match = Regex.Match(pdf, @"<< /Length (\d+)( /Filter /FlateDecode)? >>\nstream\n");
        Assert.True(match.Success);
 
        isFlateCompressed = match.Groups[2].Success;
        var length = int.Parse(match.Groups[1].Value);
        var start = match.Index + match.Length;
        return pdfBytes[start..(start + length)];
    }
 
    private static string DecodeContentStream(byte[] pdfBytes)
    {
        var raw = ExtractContentStreamBytes(pdfBytes, out var isFlateCompressed);
        if (!isFlateCompressed)
            return Encoding.Latin1.GetString(raw);
 
        using var input = new MemoryStream(raw);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return Encoding.Latin1.GetString(output.ToArray());
    }
 
    private static List<int> FindObjectIdsContaining(byte[] pdfBytes, string marker)
    {
        var pdf = Encoding.Latin1.GetString(pdfBytes);
        var results = new List<int>();
        // Lazy match is safe here: the object dicts this is used for (Image/SMask XObjects) are
        // flat, single-line, and never contain a nested "<< ... >>" of their own.
        foreach (Match m in Regex.Matches(pdf, @"(\d+) 0 obj\n(<<.*?>>)", RegexOptions.Singleline))
        {
            if (m.Groups[2].Value.Contains(marker, StringComparison.Ordinal))
                results.Add(int.Parse(m.Groups[1].Value));
        }
        return results;
    }
 
    private static (string Dict, byte[] Content) ExtractStreamByObjectId(byte[] pdfBytes, int objectId)
    {
        var pdf = Encoding.Latin1.GetString(pdfBytes);
        var objStart = pdf.IndexOf($"{objectId} 0 obj\n", StringComparison.Ordinal);
        Assert.True(objStart >= 0);
 
        var streamMatch = Regex.Match(pdf[objStart..], @"<<(.*?)>>\nstream\n", RegexOptions.Singleline);
        Assert.True(streamMatch.Success);
 
        var dict = streamMatch.Groups[1].Value;
        var length = int.Parse(Regex.Match(dict, @"/Length (\d+)").Groups[1].Value);
        var start = objStart + streamMatch.Index + streamMatch.Length;
        return (dict, pdfBytes[start..(start + length)]);
    }
 
    private static byte[] Inflate(byte[] compressed)
    {
        using var input = new MemoryStream(compressed);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }
}