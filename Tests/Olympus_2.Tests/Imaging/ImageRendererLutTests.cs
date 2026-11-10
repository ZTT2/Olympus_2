using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Tests.Imaging;

public class ImageRendererLutTests
{
    public ImageRendererLutTests() => TestEnvironment.UseInvariantNumbers();

    private static readonly WindowLevel Wl = new(50, 100);

    /// <summary>A 20×20 frame: pixel (0,0) is grey 0 under Wl, the central 4×4 block is grey 255.</summary>
    private static ImageFrame Disc()
    {
        var v = new float[20 * 20];
        for (var y = 0; y < 20; y++)
        for (var x = 0; x < 20; x++)
            v[y * 20 + x] = x is >= 4 and < 8 && y is >= 4 and < 8 ? 100 : 0;
        return new ImageFrame(20, 20, v);
    }

    /// <summary>A hand-built LUT: entry i = (R i, G 0x20, B 255 - i), opaque.</summary>
    private static ColourLut HandBuilt()
    {
        var entries = new uint[ColourLut.Size];
        for (var i = 0; i < entries.Length; i++)
            entries[i] = 0xFF000000u | ((uint)i << 16) | (0x20u << 8) | (uint)(255 - i);
        return new ColourLut("Hand built", entries);
    }

    private static byte[] Pixel(byte[] bgra, int x, int y) => bgra.AsSpan((y * 20 + x) * 4, 4).ToArray();

    [Fact]
    public void Null_lut_gives_the_same_bytes_as_no_lut()
    {
        var expected = ImageRenderer.ToBgra(Disc(), Wl, invert: false);
        Assert.Equal(expected, ImageRenderer.ToBgra(Disc(), Wl, invert: false, lut: null));
    }

    [Fact]
    public void Grey_lut_gives_the_same_bytes_as_no_lut()
    {
        foreach (var invert in new[] { false, true })
        {
            var expected = ImageRenderer.ToBgra(Disc(), Wl, invert);
            Assert.Equal(expected, ImageRenderer.ToBgra(Disc(), Wl, invert, ColourLuts.Grey));
            Assert.Equal(expected, ImageRenderer.ToBgra(Disc(), Wl, invert, ColourLuts.ByName("grey")));
        }
    }

    [Fact]
    public void Inverted_grey_lut_gives_255_minus_grey()
    {
        var inverted = ColourLuts.All.Single(l => l.Name == "Inverted Grey");
        var grey = ImageRenderer.ToBgra(Disc(), Wl, invert: false);
        var bgra = ImageRenderer.ToBgra(Disc(), Wl, invert: false, lut: inverted);
        Assert.Equal(grey.Length, bgra.Length);
        for (var i = 0; i < grey.Length; i += 4)
        {
            Assert.Equal(255 - grey[i], bgra[i]);
            Assert.Equal(255 - grey[i + 1], bgra[i + 1]);
            Assert.Equal(255 - grey[i + 2], bgra[i + 2]);
            Assert.Equal(0xFF, bgra[i + 3]);
        }
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, Pixel(bgra, 0, 0));
        Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0xFF }, Pixel(bgra, 5, 5));
    }

    [Fact]
    public void Colour_frame_ignores_lut()
    {
        var f = new ImageFrame(1, 1, new float[] { 0 }) { Rgb = new uint[] { 0x112233 } };
        var inverted = ColourLuts.All.Single(l => l.Name == "Inverted Grey");
        Assert.Equal(new byte[] { 0x33, 0x22, 0x11, 0xFF }, ImageRenderer.ToBgra(f, Wl, invert: false, lut: inverted));
        Assert.Equal(new byte[] { 0x33, 0x22, 0x11, 0xFF }, ImageRenderer.ToBgra(f, Wl, invert: false, lut: HandBuilt()));
    }

    [Fact]
    public void Hand_built_lut_maps_grey_values_to_its_entries()
    {
        var bgra = ImageRenderer.ToBgra(Disc(), Wl, invert: false, lut: HandBuilt());
        // Grey 0 -> entry 0 = R 0, G 0x20, B 0xFF; grey 255 -> entry 255 = R 0xFF, G 0x20, B 0. Bytes are B, G, R, A.
        Assert.Equal(new byte[] { 0xFF, 0x20, 0x00, 0xFF }, Pixel(bgra, 0, 0));
        Assert.Equal(new byte[] { 0x00, 0x20, 0xFF, 0xFF }, Pixel(bgra, 5, 5));
    }

    [Fact]
    public void Hand_built_lut_is_applied_after_inversion()
    {
        // With invert, grey 0 becomes 255 before the LUT, so the pixel takes entry 255.
        var bgra = ImageRenderer.ToBgra(Disc(), Wl, invert: true, lut: HandBuilt());
        Assert.Equal(new byte[] { 0x00, 0x20, 0xFF, 0xFF }, Pixel(bgra, 0, 0));
        Assert.Equal(new byte[] { 0xFF, 0x20, 0x00, 0xFF }, Pixel(bgra, 5, 5));
    }

    [Fact]
    public void RenderPng_with_lut_draws_the_lut_colours()
    {
        var png = ImageRenderer.RenderPng(Disc(), Wl, false, Array.Empty<Annotation>(),
            new ImageTextContent { ShowText = false }, scale: 1, lut: HandBuilt());
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(20, bmp.Width);
        Assert.Equal(20, bmp.Height);
        Assert.Equal(new SKColor(0x00, 0x20, 0xFF), bmp.GetPixel(0, 0));
        Assert.Equal(new SKColor(0xFF, 0x20, 0x00), bmp.GetPixel(5, 5));
    }
}
