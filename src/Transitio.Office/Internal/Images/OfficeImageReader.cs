namespace Transitio.Office;
 
// Parses just enough of PNG/JPEG container structure to get pixel dimensions, color info, and
// format validity - never decodes pixel data. Word and Excel embed the original image file bytes
// unmodified and only need this; PDF additionally uses PngPixelDecoder for PNGs.
internal static class OfficeImageReader
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
 
    internal static OfficeImageMetadata ReadMetadata(byte[] bytes)
    {
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(PngSignature))
            return ReadPngMetadata(bytes);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xD8)
            return ReadJpegMetadata(bytes);
 
        throw new NotSupportedException("Unrecognized image format - only PNG and JPEG are supported.");
    }
 
    private static OfficeImageMetadata ReadPngMetadata(byte[] bytes)
    {
        // IHDR is always the first chunk, immediately after the 8-byte signature: a 4-byte
        // length, a 4-byte type ("IHDR"), then its fixed 13-byte payload (ending at offset 28) -
        // reject anything shorter up front rather than letting a truncated file throw an
        // unhelpful IndexOutOfRangeException below.
        if (bytes.Length < 29)
            throw new NotSupportedException("The PNG file is truncated or malformed.");
 
        var width = ReadUInt32BigEndian(bytes, 16);
        var height = ReadUInt32BigEndian(bytes, 20);
        var bitDepth = bytes[24];
        var colorType = bytes[25];
        var interlaceMethod = bytes[28];
 
        if (bitDepth != 8)
            throw new NotSupportedException($"PNG bit depth {bitDepth} is not supported - only 8-bit PNGs are supported.");
        if (interlaceMethod != 0)
            throw new NotSupportedException("Interlaced PNGs are not supported.");
 
        var hasAlpha = colorType switch
        {
            0 or 2 => false,
            4 or 6 => true,
            3 => throw new NotSupportedException("Indexed (palette) PNGs are not supported."),
            _ => throw new NotSupportedException($"PNG color type {colorType} is not supported."),
        };
        var isGrayscale = colorType is 0 or 4;
 
        return new OfficeImageMetadata(OfficeImageFormat.Png, (int)width, (int)height, hasAlpha, isGrayscale);
    }
 
    private static OfficeImageMetadata ReadJpegMetadata(byte[] bytes)
    {
        var pos = 2; // past the SOI marker (FF D8)
        while (pos + 3 < bytes.Length)
        {
            if (bytes[pos] != 0xFF)
                throw new NotSupportedException("Malformed JPEG - expected a marker.");
 
            var marker = bytes[pos + 1];
            if (marker == 0xFF)
            {
                pos++; // fill byte before the real marker code
                continue;
            }
            if (marker == 0xD9 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                pos += 2; // markers with no payload (EOI, TEM, restart markers)
                continue;
            }
 
            var segmentLength = (bytes[pos + 2] << 8) | bytes[pos + 3];
            var isStartOfFrame = marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7
                or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;
 
            if (isStartOfFrame)
            {
                // The fixed SOF fields (precision, height, width, numComponents) run through
                // pos+9 - a truncated file claiming an SOF marker right at the end of the buffer
                // would otherwise throw an IndexOutOfRangeException instead of a clear error.
                if (pos + 9 >= bytes.Length)
                    throw new NotSupportedException("The JPEG file is truncated or malformed.");
 
                var precision = bytes[pos + 4];
                var height = (bytes[pos + 5] << 8) | bytes[pos + 6];
                var width = (bytes[pos + 7] << 8) | bytes[pos + 8];
                var numComponents = bytes[pos + 9];
 
                // The PDF embedding path always declares /BitsPerComponent 8 for a passed-through
                // JPEG - a non-8-bit sample precision (rare, but legal for e.g. SOF1) would silently
                // mismatch that and render as corrupted colors rather than throwing.
                if (precision != 8)
                    throw new NotSupportedException($"JPEG sample precision {precision} is not supported - only 8-bit JPEGs are supported.");
                if (numComponents == 4)
                    throw new NotSupportedException("CMYK JPEGs are not supported.");
 
                return new OfficeImageMetadata(OfficeImageFormat.Jpeg, width, height, HasAlpha: false, IsGrayscale: numComponents == 1);
            }
 
            pos += 2 + segmentLength;
        }
 
        throw new NotSupportedException("No JPEG start-of-frame marker found.");
    }
 
    private static uint ReadUInt32BigEndian(byte[] bytes, int offset)
        => ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
}