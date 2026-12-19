using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// Speed plan 4: a frame of a million pixels or more is filled in parallel blocks, into a reused buffer. The bytes must be
/// the ones the per-pixel rule gives (window, inversion, LUT, colour frames).
/// </summary>
public class ImageRendererLargeFrameTests
{
    public ImageRendererLargeFrameTests() => TestEnvironment.UseInvariantNumbers();

    private const int Width = 1100, Height = 1000;   // 1.1 M pixels: the parallel path

    private static ImageFrame Frame(bool integers)
    {
        var random = new Random(7);
        var values = new float[Width * Height];
        for (var i = 0; i < values.Length; i++) values[i] = integers ? random.Next(-1024, 3000) : (float)(random.NextDouble() * 4000 - 1024);
        return new ImageFrame(Width, Height, values);
    }

    private static void AssertPixels(byte[] bgra, Func<int, (byte B, byte G, byte R)> expected)
    {
        for (var i = 0; i < Width * Height; i++)
        {
            var (b, g, r) = expected(i);
            if (bgra[i * 4] != b || bgra[i * 4 + 1] != g || bgra[i * 4 + 2] != r || bgra[i * 4 + 3] != 0xFF)
                Assert.Fail($"pixel {i}: expected {b},{g},{r},255, got {bgra[i * 4]},{bgra[i * 4 + 1]},{bgra[i * 4 + 2]},{bgra[i * 4 + 3]}");
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_large_grey_frame_maps_every_pixel_through_the_window(bool integers, bool invert)
    {
        var frame = Frame(integers);
        var wl = new WindowLevel(400, 1500);

        var bgra = ImageRenderer.ToBgra(frame, wl, invert);

        AssertPixels(bgra, i =>
        {
            var g = wl.Map(frame.Values[i]);
            if (invert) g = (byte)(255 - g);
            return (g, g, g);
        });
    }

    [Fact]
    public void A_large_frame_with_a_colour_lut_takes_the_lut_colour_of_each_grey_level()
    {
        var frame = Frame(integers: true);
        var wl = new WindowLevel(400, 1500);
        var entries = new uint[ColourLut.Size];
        for (var i = 0; i < entries.Length; i++) entries[i] = 0xFF000000u | ((uint)i << 16) | (0x20u << 8) | (uint)(255 - i);
        var lut = new ColourLut("Hand built", entries);

        var bgra = ImageRenderer.ToBgra(frame, wl, false, lut);

        AssertPixels(bgra, i =>
        {
            var c = entries[wl.Map(frame.Values[i])];
            return ((byte)(c & 0xFF), (byte)((c >> 8) & 0xFF), (byte)((c >> 16) & 0xFF));
        });
    }

    [Fact]
    public void A_large_colour_frame_keeps_its_colours()
    {
        var rgb = new uint[Width * Height];
        for (var i = 0; i < rgb.Length; i++) rgb[i] = (uint)(i * 2654435761u) & 0xFFFFFFu;
        var frame = new ImageFrame(Width, Height, new float[Width * Height]) { Rgb = rgb };

        var bgra = ImageRenderer.ToBgra(frame, new WindowLevel(0, 100), invert: true);

        AssertPixels(bgra, i => ((byte)(rgb[i] & 0xFF), (byte)((rgb[i] >> 8) & 0xFF), (byte)((rgb[i] >> 16) & 0xFF)));
    }

    [Fact]
    public void FillBgra_reuses_the_buffer_and_overwrites_every_pixel()
    {
        var frame = Frame(integers: true);
        var buffer = new byte[Width * Height * 4];
        Array.Fill(buffer, (byte)0x7F);

        ImageRenderer.FillBgra(frame, new WindowLevel(400, 1500), false, null, buffer);

        Assert.Equal(ImageRenderer.ToBgra(frame, new WindowLevel(400, 1500), false), buffer);
        Assert.Throws<ArgumentException>(() => ImageRenderer.FillBgra(frame, new WindowLevel(400, 1500), false, null, new byte[16]));
    }
}
