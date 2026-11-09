using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

public class PhotoLoaderTests
{
    private static string WritePng(int width)
    {
        var dir = Path.Combine(TestEnvironment.Root, "PhotoLoader");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{Guid.NewGuid():N}.png");
        using var bmp = new WriteableBitmap(new PixelSize(width, 4), new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using (var file = File.Create(path))
            bmp.Save(file, new PngBitmapEncoderOptions());
        return path;
    }

    [AvaloniaFact]
    public async Task PhotoLoader_returns_null_for_a_missing_file()
    {
        PhotoLoader.Clear();
        Assert.Null(await PhotoLoader.LoadAsync(Path.Combine(TestEnvironment.Root, "nope.png"), 200));
        Assert.Null(await PhotoLoader.LoadAsync(null, 200));
    }

    [AvaloniaFact]
    public async Task PhotoLoader_decodes_to_the_requested_width()
    {
        PhotoLoader.Clear();
        var path = WritePng(800);
        try
        {
            var bmp = await PhotoLoader.LoadAsync(path, 200);
            Assert.NotNull(bmp);
            Assert.Equal(200, bmp!.PixelSize.Width);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_does_not_enlarge_a_narrow_photo()
    {
        PhotoLoader.Clear();
        var path = WritePng(100);
        try
        {
            var bmp = await PhotoLoader.LoadAsync(path, 200);
            Assert.NotNull(bmp);
            Assert.Equal(100, bmp!.PixelSize.Width);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_returns_the_cached_bitmap_for_an_unchanged_file()
    {
        PhotoLoader.Clear();
        var path = WritePng(800);
        try
        {
            var a = await PhotoLoader.LoadAsync(path, 200);
            var b = await PhotoLoader.LoadAsync(path, 200);
            Assert.NotNull(a);
            Assert.Same(a, b);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_reloads_when_the_file_changes()
    {
        PhotoLoader.Clear();
        var path = WritePng(800);
        try
        {
            var a = await PhotoLoader.LoadAsync(path, 200);
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(5));
            var b = await PhotoLoader.LoadAsync(path, 200);
            Assert.NotNull(b);
            Assert.NotSame(a, b);
        }
        finally { File.Delete(path); }
    }
}
