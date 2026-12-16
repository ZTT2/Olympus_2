using System;
using System.Linq;
using System.Text;
using Olympus.Sync.Contracts;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.TestSupport;
using SkiaSharp;
using Xunit;

namespace Olympus_2.Tests.Services;

/// <summary>The small PNG made from the picture that the user chose for a site group (D378).</summary>
public class SiteGroupPictureTests
{
    private static SKBitmap Made(byte[] image, string name = "logo.png")
    {
        var png = SiteGroupPicture.Make(image, name);
        Assert.Null(SiteGroupImageRules.Problem(png));
        return SKBitmap.Decode(png);
    }

    [Theory]
    [InlineData(1000, 500, 256, 128)]
    [InlineData(300, 1200, 64, 256)]
    [InlineData(40, 20, 40, 20)]       // a small one is not made larger
    [InlineData(3000, 2, 256, 1)]
    public void The_proportions_stay_and_the_long_side_is_256_at_most(int width, int height, int madeWidth, int madeHeight)
    {
        using var made = Made(TestPictures.Draw(width, height, c => c.Clear(SKColors.Teal)));
        Assert.Equal((madeWidth, madeHeight), (made.Width, made.Height));
    }

    [Fact]
    public void Transparent_parts_stay_transparent()
    {
        using var made = Made(TestPictures.Disc(SKColors.Black, 600, 600));
        Assert.Equal(0, made.GetPixel(0, 0).Alpha);
        Assert.Equal(255, made.GetPixel(128, 128).Alpha);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png, "a.png")]
    [InlineData(SKEncodedImageFormat.Jpeg, "a.jpg")]
    [InlineData(SKEncodedImageFormat.Webp, "a.webp")]
    public void Each_kind_of_picture_becomes_a_png(SKEncodedImageFormat format, string name)
    {
        using var made = Made(TestPictures.Draw(80, 40, c => c.Clear(SKColors.Red), format, 95), name);
        Assert.Equal((80, 40), (made.Width, made.Height));
        Assert.True(made.GetPixel(40, 20) is { Red: > 230, Green: < 30, Blue: < 30 });
    }

    [Fact]
    public void A_bmp_and_the_first_frame_of_a_gif_are_read()
    {
        // 1 by 1 pixel, 24 bits, red.
        byte[] bmp = [0x42, 0x4D, 58, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0, 40, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0];
        using (var made = Made(bmp, "a.bmp")) Assert.Equal((1, 1), (made.Width, made.Height));
        using (var made = Made(Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"), "a.gif")) Assert.Equal((1, 1), (made.Width, made.Height));
    }

    [Fact]
    public void A_phone_photo_is_turned_upright_and_loses_its_camera_data()
    {
        // 40 by 20, the left half red and the right half blue, marked "turn a quarter to the right" (EXIF orientation 6).
        var jpeg = TestPictures.Draw(40, 20, c =>
        {
            c.Clear(SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            c.DrawRect(0, 0, 20, 20, red);
        }, SKEncodedImageFormat.Jpeg, 95);
        byte[] exif = [0xFF, 0xE1, 0x00, 0x22, .. "Exif"u8, 0, 0, .. "MM"u8, 0, 0x2A, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];

        var png = SiteGroupPicture.Make([0xFF, 0xD8, .. exif, .. jpeg[2..]], "photo.jpg");

        using var made = SKBitmap.Decode(png);
        Assert.Equal((20, 40), (made.Width, made.Height));
        Assert.True(made.GetPixel(10, 5).Red > made.GetPixel(10, 5).Blue);      // the left side is at the top now
        Assert.True(made.GetPixel(10, 35).Blue > made.GetPixel(10, 35).Red);
        Assert.DoesNotContain("Exif", Encoding.Latin1.GetString(png), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_picture_that_is_too_heavy_is_made_smaller_in_steps()
    {
        var random = new Random(4);
        using var noise = new SKBitmap(new SKImageInfo(512, 512, SKColorType.Rgba8888, SKAlphaType.Premul));
        noise.Pixels = Enumerable.Range(0, 512 * 512).Select(_ => new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256))).ToArray();
        using var image = SKImage.FromBitmap(noise);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        var png = SiteGroupPicture.Make(data.ToArray(), "noise.png");

        Assert.True(png.Length <= SiteGroupImageRules.MaxBytes);
        using var made = SKBitmap.Decode(png);
        Assert.True(made.Width < 256 && made.Width >= 96 && made.Width == made.Height);
    }

    [Fact]
    public void What_is_not_a_picture_is_refused_with_its_name()
    {
        foreach (var bytes in new[] { [], "not a picture at all"u8.ToArray(), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0] })
            Assert.Contains("notes.png", Assert.Throws<ArgumentException>(() => SiteGroupPicture.Make(bytes, @"C:\Private\notes.png")).Message);
        Assert.DoesNotContain("Private", Assert.Throws<ArgumentException>(() => SiteGroupPicture.Make([], @"C:\Private\notes.png")).Message);
    }

    [Theory]
    [InlineData("logo.svg", "<svg xmlns='http://www.w3.org/2000/svg'/>")]
    [InlineData("logo.png", "<?xml version='1.0'?>\r\n<svg width='1'/>")]
    [InlineData("logo.svgz", "packed")]
    public void An_svg_gets_the_advice_to_save_it_as_a_png(string name, string text) =>
        Assert.Contains("save it as a PNG", Assert.Throws<ArgumentException>(() => SiteGroupPicture.Make(Encoding.UTF8.GetBytes(text), name)).Message);
}
