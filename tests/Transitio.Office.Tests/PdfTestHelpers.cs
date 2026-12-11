using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
 
namespace Transitio.Office.Tests;
 
// Parsing helpers for the PDFs the builders generate. There's no PDF reader in the BCL, so tests
// read the (deliberately simple, single-line-per-object) output directly.
internal static class PdfTestHelpers
{
    internal sealed record TextOp(string Font, double Size, double X, double Y, string Text);
 
    internal static byte[] Save(PdfDocumentBuilder builder)
    {
        using var stream = new MemoryStream();
        builder.Save(stream);
        return stream.ToArray();
    }
 
    internal static string AsText(byte[] pdf) => Encoding.Latin1.GetString(pdf);
 
    // Every page content stream, in file (= page) order, decompressed. Image XObjects put /Length
    // last in their dictionary, so this pattern only ever matches content streams.
    internal static List<string> ContentStreams(byte[] pdf)
    {
        var text = AsText(pdf);
        var streams = new List<string>();
        foreach (Match match in Regex.Matches(text, @"<< /Length (\d+)( /Filter /FlateDecode)? >>\nstream\n"))
        {
            var length = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var start = match.Index + match.Length;
            var raw = pdf[start..(start + length)];
            streams.Add(Encoding.Latin1.GetString(match.Groups[2].Success ? Inflate(raw) : raw));
        }
        return streams;
    }
 
    internal static List<TextOp> TextOps(string content)
        => Regex.Matches(content, @"BT\n/(\S+) ([\d.]+) Tf\n(-?[\d.]+) (-?[\d.]+) Td\n\((.*)\) Tj\nET")
            .Select(m => new TextOp(
                m.Groups[1].Value,
                double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture),
                m.Groups[5].Value))
            .ToList();
 
    internal static List<string> PageDictionaries(byte[] pdf)
        => Regex.Matches(AsText(pdf), @"<< /Type /Page /Parent [^\n]*>>")
            .Select(m => m.Value)
            .ToList();
 
    internal static List<string> DictionariesContaining(byte[] pdf, string marker)
        => Regex.Matches(AsText(pdf), @"\d+ 0 obj\n(<<[^\n]*>>)\n")
            .Select(m => m.Groups[1].Value)
            .Where(dict => dict.Contains(marker, StringComparison.Ordinal))
            .ToList();
 
    // The checks that matter most for a hand-written PDF: every xref entry points at its object,
    // /Size matches, and no object reference dangles.
    internal static void AssertStructurallyValid(byte[] pdf)
    {
        var text = AsText(pdf);
 
        var xrefStart = text.LastIndexOf("\nxref\n", StringComparison.Ordinal) + 1;
        var header = Regex.Match(text[xrefStart..], @"xref\n0 (\d+)\n");
        Assert.True(header.Success);
        var count = int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture);
 
        var entries = Regex.Matches(text[(xrefStart + header.Length)..], @"(\d{10}) (\d{5}) ([nf]) \n").Take(count).ToList();
        Assert.Equal(count, entries.Count);
 
        for (var id = 1; id < count; id++)
        {
            var offset = int.Parse(entries[id].Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.StartsWith($"{id} 0 obj\n", text[offset..]);
        }
 
        Assert.Equal(count, int.Parse(Regex.Match(text, @"/Size (\d+)").Groups[1].Value, CultureInfo.InvariantCulture));
 
        // Look for references in the object structure only: stream bodies are content/binary data,
        // where a stroke-colour operator like "0 0 0 RG" would otherwise read as a reference to
        // object 0. The (?![A-Za-z]) also stops "... 0 R" matching the start of an operator.
        var structure = Regex.Replace(text, @"stream\n[\s\S]*?\nendstream", "stream\nendstream");
        foreach (Match reference in Regex.Matches(structure, @"(?<![\d.])(\d+) 0 R(?![A-Za-z])"))
        {
            var id = int.Parse(reference.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.InRange(id, 1, count - 1);
        }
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