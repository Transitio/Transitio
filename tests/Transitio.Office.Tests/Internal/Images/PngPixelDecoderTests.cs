namespace Transitio.Office.Tests;
 
public class PngPixelDecoderTests
{
    [Fact]
    public void Decode_GrayscaleNoneFilter_ReturnsExactPixelBytes()
    {
        byte[] raw = { 10, 20, 30, 40 }; // 2x2, 1 channel
        var png = TestImages.BuildPng(2, 2, colorType: 0, raw, filterType: 0);
 
        var result = PngPixelDecoder.Decode(png);
 
        Assert.Equal(raw, result.ColorSamples);
        Assert.Null(result.AlphaSamples);
        Assert.True(result.IsGrayscale);
    }
 
    [Fact]
    public void Decode_RgbSubFilter_ReconstructsOriginalBytes()
    {
        byte[] raw = { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120 }; // 2x2 RGB
        var png = TestImages.BuildPng(2, 2, colorType: 2, raw, filterType: 1);
 
        var result = PngPixelDecoder.Decode(png);
 
        Assert.Equal(raw, result.ColorSamples);
        Assert.False(result.IsGrayscale);
    }
 
    [Fact]
    public void Decode_RgbUpFilter_ReconstructsOriginalBytes()
    {
        byte[] raw = { 5, 15, 25, 35, 45, 55, 200, 210, 220, 230, 240, 250 };
        var png = TestImages.BuildPng(2, 2, colorType: 2, raw, filterType: 2);
 
        var result = PngPixelDecoder.Decode(png);
 
        Assert.Equal(raw, result.ColorSamples);
    }
 
    [Fact]
    public void Decode_RgbAverageFilter_ReconstructsOriginalBytes()
    {
        byte[] raw = { 1, 2, 3, 100, 101, 102, 250, 249, 248, 10, 11, 12 };
        var png = TestImages.BuildPng(2, 2, colorType: 2, raw, filterType: 3);
 
        var result = PngPixelDecoder.Decode(png);
 
        Assert.Equal(raw, result.ColorSamples);
    }
 
    [Fact]
    public void Decode_RgbPaethFilter_ReconstructsOriginalBytes()
    {
        byte[] raw = { 0, 128, 255, 64, 32, 16, 200, 100, 50, 25, 12, 6 };
        var png = TestImages.BuildPng(2, 2, colorType: 2, raw, filterType: 4);
 
        var result = PngPixelDecoder.Decode(png);
 
        Assert.Equal(raw, result.ColorSamples);
    }
 
    [Fact]
    public void Decode_GrayscaleAlpha_SplitsColorAndAlphaChannels()
    {
        // 2x1 gray+alpha: pixel 0 = (gray 100, alpha 255), pixel 1 = (gray 200, alpha 128)
        byte[] raw = { 100, 255, 200, 128 };
        var png = TestImages.BuildPng(2, 1, colorType: 4, raw, filterType: 0);
 
        var result = PngPixelDecoder.Decode(png);
 
        Assert.Equal(new byte[] { 100, 200 }, result.ColorSamples);
        Assert.Equal(new byte[] { 255, 128 }, result.AlphaSamples);
        Assert.True(result.IsGrayscale);
    }
 
    [Fact]
    public void Decode_Rgba_SplitsColorAndAlphaChannels()
    {
        // 2x1 RGBA: pixel 0 = (255,0,0,255) opaque red, pixel 1 = (0,255,0,128) translucent green
        byte[] raw = { 255, 0, 0, 255, 0, 255, 0, 128 };
        var png = TestImages.BuildPng(2, 1, colorType: 6, raw, filterType: 0);
 
        var result = PngPixelDecoder.Decode(png);
 
        Assert.Equal(new byte[] { 255, 0, 0, 0, 255, 0 }, result.ColorSamples);
        Assert.Equal(new byte[] { 255, 128 }, result.AlphaSamples);
        Assert.False(result.IsGrayscale);
    }
}