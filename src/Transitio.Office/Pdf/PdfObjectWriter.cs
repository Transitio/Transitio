using System.Text;
 
namespace Transitio.Office;
 
// The byte-exact PDF object/xref/trailer emitter. Builds the whole file into one in-memory
// buffer and reads its own Position immediately before writing each object, so cross-reference
// offsets are exact - this is the single highest-risk file in the package: a single off-by-one
// here produces a file that triggers "repair" in Acrobat or is rejected outright.
internal sealed class PdfObjectWriter
{
    private readonly MemoryStream _stream = new();
    private readonly List<long> _offsets = new() { 0 }; // index 0 is the free-list head, never a real object
    private int _nextId = 1;
 
    internal int AllocateId() => _nextId++;
 
    internal void WriteHeader()
    {
        WriteRaw("%PDF-1.7\n");
        _stream.Write(new byte[] { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' });
    }
 
    internal void BeginObject(int id)
    {
        while (_offsets.Count <= id)
            _offsets.Add(0);
        _offsets[id] = _stream.Position;
        WriteRaw($"{id} 0 obj\n");
    }
 
    internal void WriteDictionary(string body) => WriteRaw($"<< {body} >>\n");
 
    internal void WriteStream(byte[] content, string? filter = null)
    {
        var filterClause = filter != null ? $" /Filter /{filter}" : "";
        WriteRaw($"<< /Length {content.Length}{filterClause} >>\nstream\n");
        _stream.Write(content, 0, content.Length);
        WriteRaw("\nendstream\n");
    }
 
    // For stream objects needing a dictionary body beyond a simple /Length [/Filter] - e.g.
    // image XObjects, which also carry /Type, /Subtype, /Width, /Height, /ColorSpace, etc.
    internal void WriteStream(string dictionaryBody, byte[] content)
    {
        WriteRaw($"<< {dictionaryBody} /Length {content.Length} >>\nstream\n");
        _stream.Write(content, 0, content.Length);
        WriteRaw("\nendstream\n");
    }
 
    internal void EndObject() => WriteRaw("endobj\n");
 
    internal void WriteXrefAndTrailer(int rootObjectId)
    {
        var xrefOffset = _stream.Position;
        var count = _offsets.Count;
 
        WriteRaw($"xref\n0 {count}\n");
        WriteRaw("0000000000 65535 f \n");
        for (var i = 1; i < count; i++)
            WriteRaw($"{_offsets[i]:D10} 00000 n \n");
 
        WriteRaw("trailer\n");
        WriteRaw($"<< /Size {count} /Root {rootObjectId} 0 R >>\n");
        WriteRaw("startxref\n");
        WriteRaw($"{xrefOffset}\n");
        WriteRaw("%%EOF");
    }
 
    internal byte[] ToArray() => _stream.ToArray();
 
    private void WriteRaw(string text)
    {
        var bytes = Encoding.Latin1.GetBytes(text);
        _stream.Write(bytes, 0, bytes.Length);
    }
}