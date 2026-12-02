namespace Transitio.Office;
 
// Used to deduplicate images by content (not reference) across Word, Excel, and PDF - the same
// image bytes added multiple times should be embedded once and referenced repeatedly.
internal sealed class ByteArrayComparer : IEqualityComparer<byte[]>
{
    internal static readonly ByteArrayComparer Instance = new();
 
    public bool Equals(byte[]? x, byte[]? y)
        => x is not null && y is not null && x.AsSpan().SequenceEqual(y);
 
    public int GetHashCode(byte[] obj)
    {
        var hash = new HashCode();
        hash.AddBytes(obj);
        return hash.ToHashCode();
    }
}