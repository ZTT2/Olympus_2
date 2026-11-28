using System.Security.Cryptography;
using Olympus_2.Data;
using Olympus_2.Services;
using SkiaSharp;

namespace Olympus_2.Tests.Services;

/// <summary>The content image store: hash-named PNG files, scaling, the 20 MB limit, resolving stored paths and the orphan sweep.</summary>
public sealed class ContentImageStoreTests : IDisposable
{
    // Each test uses its own folder under the throw-away test Assets folder (TestEnvironment points the data folder at a temp dir).
    private readonly string subfolder = "TestSuites/images-test-" + Guid.NewGuid().ToString("N");
    private readonly ContentImageStore store;

    public ContentImageStoreTests() => store = new ContentImageStore(subfolder);

    public void Dispose()
    {
        var folder = FolderPath();
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private string FolderPath() => Path.Combine(GlobalConfig.assetsRoot, subfolder.Replace('/', Path.DirectorySeparatorChar));

    private static byte[] Encode(int width, int height, SKEncodedImageFormat format, SKColor? color = null)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color ?? new SKColor(30, 90, 160));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }

    private static byte[] Png(int width, int height, SKColor? color = null) => Encode(width, height, SKEncodedImageFormat.Png, color);

    /// <summary>A 24-bit uncompressed BMP file (Skia has no BMP encoder).</summary>
    private static byte[] Bmp(int width, int height)
    {
        var rowBytes = (width * 3 + 3) / 4 * 4;
        var size = 54 + rowBytes * height;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)'B'); w.Write((byte)'M');
        w.Write(size); w.Write(0); w.Write(54);
        w.Write(40); w.Write(width); w.Write(height);
        w.Write((short)1); w.Write((short)24); w.Write(0);
        w.Write(rowBytes * height); w.Write(2835); w.Write(2835); w.Write(0); w.Write(0);
        var row = new byte[rowBytes];
        for (var x = 0; x < width; x++) { row[x * 3] = 160; row[x * 3 + 1] = 90; row[x * 3 + 2] = 30; }
        for (var y = 0; y < height; y++) w.Write(row);
        w.Flush();
        return ms.ToArray();
    }

    private static string HashName(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()[..32] + ".png";

    private static (int Width, int Height) SizeOf(byte[] png)
    {
        using var codec = SKCodec.Create(new MemoryStream(png));
        return (codec.Info.Width, codec.Info.Height);
    }

    private string[] FilesInFolder() => Directory.Exists(FolderPath()) ? Directory.GetFiles(FolderPath()) : Array.Empty<string>();

    // ------------------------------------------------------------------ adding

    [Fact]
    public async Task A_picture_is_stored_as_a_png_named_by_the_hash_of_its_own_bytes()
    {
        var stored = await store.AddAsync(Png(200, 100), CancellationToken.None);

        Assert.NotNull(stored);
        Assert.StartsWith(subfolder + "/", stored);
        var name = stored![(subfolder.Length + 1)..];
        Assert.Matches("^[0-9a-f]{32}\\.png$", name);

        var bytes = store.ReadBytes(stored)!;
        Assert.Equal(HashName(bytes), name);
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        Assert.True(store.Exists(stored));
        Assert.Single(FilesInFolder());
    }

    [Fact]
    public async Task The_same_picture_twice_is_stored_once_under_the_same_path()
    {
        var first = await store.AddAsync(Png(200, 100), CancellationToken.None);
        var second = await store.AddAsync(Png(200, 100), CancellationToken.None);

        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Single(FilesInFolder());
    }

    [Fact]
    public async Task A_stored_file_is_never_overwritten()
    {
        var stored = (await store.AddAsync(Png(50, 50), CancellationToken.None))!;
        var file = store.Resolve(stored)!;
        var before = File.ReadAllBytes(file);

        await store.AddAsync(Png(50, 50), CancellationToken.None);

        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.Single(FilesInFolder());
    }

    [Fact]
    public async Task A_picture_longer_than_1600_pixels_is_scaled_down_and_a_small_one_is_not_enlarged()
    {
        var big = await store.AddAsync(Png(2000, 1000), CancellationToken.None);
        var small = await store.AddAsync(Png(300, 200, new SKColor(200, 10, 10)), CancellationToken.None);

        Assert.Equal((1600, 800), SizeOf(store.ReadBytes(big)!));
        Assert.Equal((300, 200), SizeOf(store.ReadBytes(small)!));
    }

    [Fact]
    public async Task A_tall_picture_is_scaled_by_its_long_side()
    {
        var stored = await store.AddAsync(Png(800, 3200), CancellationToken.None);

        Assert.Equal((400, 1600), SizeOf(store.ReadBytes(stored)!));
    }

    [Fact]
    public async Task The_size_limit_comes_from_the_constructor()
    {
        var small = new ContentImageStore(subfolder, maxPixels: 100);

        var stored = await small.AddAsync(Png(400, 200), CancellationToken.None);

        Assert.Equal((100, 50), SizeOf(small.ReadBytes(stored)!));
    }

    [Fact]
    public async Task Jpeg_bmp_and_webp_pictures_are_accepted_and_stored_as_png()
    {
        var jpeg = await store.AddAsync(Encode(120, 80, SKEncodedImageFormat.Jpeg), CancellationToken.None);
        var bmp = await store.AddAsync(Bmp(64, 48), CancellationToken.None);
        var webp = await store.AddAsync(Encode(90, 60, SKEncodedImageFormat.Webp), CancellationToken.None);

        Assert.NotNull(jpeg);
        Assert.NotNull(bmp);
        Assert.NotNull(webp);
        Assert.Equal((120, 80), SizeOf(store.ReadBytes(jpeg)!));
        Assert.Equal((64, 48), SizeOf(store.ReadBytes(bmp)!));
        Assert.Equal((90, 60), SizeOf(store.ReadBytes(webp)!));
        foreach (var path in new[] { jpeg, bmp, webp })
        {
            using var codec = SKCodec.Create(new MemoryStream(store.ReadBytes(path)!));
            Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        }
    }

    /// <summary>A JPEG whose pixels are stored unrotated and whose EXIF orientation tag asks for <paramref name="orientation"/> (phone camera style).</summary>
    private static byte[] JpegWithOrientation(int width, int height, ushort orientation)
    {
        var jpeg = Encode(width, height, SKEncodedImageFormat.Jpeg);
        var exif = new List<byte> { (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'I', (byte)'I', 0x2A, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)orientation, (byte)(orientation >> 8), 0, 0, 0, 0, 0, 0 };
        var length = exif.Count + 2;
        var result = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length };
        result.AddRange(exif);
        result.AddRange(jpeg.Skip(2));
        return result.ToArray();
    }

    [Fact]
    public async Task A_photo_whose_exif_orientation_says_rotated_is_stored_upright()
    {
        var stored = await store.AddAsync(JpegWithOrientation(120, 80, 6), CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal((80, 120), SizeOf(store.ReadBytes(stored)!));
    }

    [Fact]
    public async Task A_photo_with_the_normal_exif_orientation_keeps_its_size()
    {
        var stored = await store.AddAsync(JpegWithOrientation(120, 80, 1), CancellationToken.None);

        Assert.Equal((120, 80), SizeOf(store.ReadBytes(stored)!));
    }

    [Fact]
    public async Task Bytes_that_are_not_a_picture_give_null_and_no_file()
    {
        var garbage = new byte[2048];
        new Random(5).NextBytes(garbage);

        Assert.Null(await store.AddAsync(garbage, CancellationToken.None));
        Assert.Null(await store.AddAsync(Array.Empty<byte>(), CancellationToken.None));
        Assert.Null(await store.AddAsync(null!, CancellationToken.None));
        Assert.Empty(FilesInFolder());
    }

    [Fact]
    public async Task A_source_over_20_MB_gives_null_and_no_file()
    {
        var tooBig = new byte[20 * 1024 * 1024 + 1];

        Assert.Null(await store.AddAsync(tooBig, CancellationToken.None));
        Assert.Empty(FilesInFolder());
    }

    [Fact]
    public async Task A_cancelled_add_throws_and_leaves_no_file()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.AddAsync(Png(100, 100), cts.Token));
        Assert.Empty(FilesInFolder());
    }

    [Fact]
    public async Task No_temporary_file_is_left_behind()
    {
        await store.AddAsync(Png(100, 100), CancellationToken.None);

        Assert.DoesNotContain(FilesInFolder(), f => f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------ importing stored PNGs

    [Fact]
    public async Task Imported_png_bytes_are_written_unchanged_under_their_own_hash_and_only_once()
    {
        var png = Png(2400, 1200);   // larger than the limit: import does not scale

        var first = await store.AddStoredAsync(png, CancellationToken.None);
        var second = await store.AddStoredAsync(png, CancellationToken.None);

        Assert.Equal($"{subfolder}/{HashName(png)}", first);
        Assert.Equal(first, second);
        Assert.Equal(png, store.ReadBytes(first));
        Assert.Single(FilesInFolder());
    }

    [Fact]
    public async Task Imported_bytes_must_be_a_complete_PNG_not_another_format_or_a_truncated_file()
    {
        var png = Png(40, 40);

        Assert.Null(await store.AddStoredAsync(Encode(40, 40, SKEncodedImageFormat.Jpeg), CancellationToken.None));
        Assert.Null(await store.AddStoredAsync(png[..(png.Length / 2)], CancellationToken.None));
        Assert.Empty(FilesInFolder());
        Assert.NotNull(await store.AddStoredAsync(png, CancellationToken.None));
    }

    [Fact]
    public async Task Adding_a_picture_that_is_already_stored_makes_it_recent_again()
    {
        var png = Png(40, 40);
        var stored = (await store.AddStoredAsync(png, CancellationToken.None))!;
        File.SetLastWriteTimeUtc(store.Resolve(stored)!, DateTime.UtcNow.AddDays(-90));

        await store.AddStoredAsync(png, CancellationToken.None);

        Assert.Equal(0, store.Sweep(new HashSet<string>(), DateTime.UtcNow.AddDays(-30)));
        Assert.True(store.Exists(stored));
    }

    [Fact]
    public async Task Sweep_leaves_files_that_are_not_pictures_alone()
    {
        var stored = (await store.AddStoredAsync(Png(40, 40), CancellationToken.None))!;
        var stray = Path.Combine(Path.GetDirectoryName(store.Resolve(stored)!)!, "Thumbs.db");
        File.WriteAllText(stray, "x");
        File.SetLastWriteTimeUtc(stray, DateTime.UtcNow.AddDays(-90));
        File.SetLastWriteTimeUtc(store.Resolve(stored)!, DateTime.UtcNow.AddDays(-90));

        Assert.Equal(1, store.Sweep(new HashSet<string>(), DateTime.UtcNow.AddDays(-30)));
        Assert.True(File.Exists(stray));
    }

    [Fact]
    public async Task Imported_bytes_that_are_not_an_image_are_rejected()
    {
        var garbage = new byte[512];
        new Random(9).NextBytes(garbage);

        Assert.Null(await store.AddStoredAsync(garbage, CancellationToken.None));
        Assert.Null(await store.AddStoredAsync(Array.Empty<byte>(), CancellationToken.None));
        Assert.Empty(FilesInFolder());
    }

    // ------------------------------------------------------------------ resolving

    [Fact]
    public async Task A_stored_path_resolves_to_its_file()
    {
        var stored = (await store.AddAsync(Png(60, 60), CancellationToken.None))!;

        var file = store.Resolve(stored);

        Assert.NotNull(file);
        Assert.True(Path.IsPathRooted(file));
        Assert.True(File.Exists(file));
        Assert.Equal(stored, GlobalConfig.ToStoredAssetPath(file));
        Assert.True(store.Exists(stored));
        Assert.NotEmpty(store.ReadBytes(stored)!);
    }

    [Fact]
    public void A_missing_file_or_folder_gives_null_and_false_and_never_throws()
    {
        var missing = $"{subfolder}/{new string('a', 32)}.png";

        Assert.False(Directory.Exists(FolderPath()));
        Assert.Null(store.Resolve(missing));
        Assert.False(store.Exists(missing));
        Assert.Null(store.ReadBytes(missing));
    }

    [Fact]
    public async Task A_missing_file_in_an_existing_folder_gives_null()
    {
        await store.AddAsync(Png(40, 40), CancellationToken.None);
        var missing = $"{subfolder}/{new string('b', 32)}.png";

        Assert.Null(store.Resolve(missing));
        Assert.False(store.Exists(missing));
        Assert.Null(store.ReadBytes(missing));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_stored_path_gives_null(string? stored)
    {
        Assert.Null(store.Resolve(stored));
        Assert.False(store.Exists(stored));
        Assert.Null(store.ReadBytes(stored));
    }

    [Fact]
    public async Task A_rooted_path_or_one_that_escapes_the_folder_gives_null()
    {
        var stored = (await store.AddAsync(Png(40, 40), CancellationToken.None))!;
        var absolute = store.Resolve(stored)!;
        var name = Path.GetFileName(absolute);

        Assert.Null(store.Resolve(absolute));                                    // rooted
        Assert.Null(store.Resolve("/" + stored));
        Assert.Null(store.Resolve($"{subfolder}/../{subfolder.Split('/').Last()}-other/{name}"));   // leaves the folder
        Assert.Null(store.Resolve($"{subfolder}/../../{subfolder}/../{name}"));
        Assert.Null(store.Resolve($"{subfolder}/../../../outside.png"));
        Assert.Null(store.ReadBytes($"{subfolder}/../../../outside.png"));
    }

    [Fact]
    public async Task A_file_in_another_folder_does_not_resolve_even_when_it_exists()
    {
        var otherSubfolder = "TestSuites/other-test-" + Guid.NewGuid().ToString("N");
        var other = new ContentImageStore(otherSubfolder);
        try
        {
            var stored = (await other.AddAsync(Png(40, 40), CancellationToken.None))!;

            Assert.True(other.Exists(stored));
            Assert.Null(store.Resolve(stored));
            Assert.False(store.Exists(stored));
            Assert.Null(store.ReadBytes(stored));
        }
        finally
        {
            var folder = Path.Combine(GlobalConfig.assetsRoot, otherSubfolder.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    // ------------------------------------------------------------------ sweep

    [Fact]
    public async Task Sweep_deletes_only_files_that_are_unreferenced_and_old()
    {
        var keptReferenced = (await store.AddAsync(Png(50, 50, new SKColor(1, 2, 3)), CancellationToken.None))!;
        var deletedOld = (await store.AddAsync(Png(50, 50, new SKColor(4, 5, 6)), CancellationToken.None))!;
        var keptRecent = (await store.AddAsync(Png(50, 50, new SKColor(7, 8, 9)), CancellationToken.None))!;
        var deletedOld2 = (await store.AddAsync(Png(50, 50, new SKColor(10, 11, 12)), CancellationToken.None))!;

        var old = DateTime.UtcNow.AddDays(-60);
        foreach (var path in new[] { keptReferenced, deletedOld, deletedOld2 })
            File.SetLastWriteTimeUtc(store.Resolve(path)!, old);
        File.SetLastWriteTimeUtc(store.Resolve(keptRecent)!, DateTime.UtcNow.AddDays(-1));

        var count = store.Sweep(new HashSet<string> { keptReferenced }, DateTime.UtcNow.AddDays(-30));

        Assert.Equal(2, count);
        Assert.True(store.Exists(keptReferenced));
        Assert.True(store.Exists(keptRecent));
        Assert.False(store.Exists(deletedOld));
        Assert.False(store.Exists(deletedOld2));
        Assert.Equal(2, FilesInFolder().Length);
    }

    [Fact]
    public async Task Sweep_compares_stored_paths_without_regard_to_case()
    {
        var stored = (await store.AddAsync(Png(50, 50), CancellationToken.None))!;
        File.SetLastWriteTimeUtc(store.Resolve(stored)!, DateTime.UtcNow.AddDays(-60));

        var count = store.Sweep(new HashSet<string> { stored.ToUpperInvariant() }, DateTime.UtcNow.AddDays(-30));

        Assert.Equal(0, count);
        Assert.True(store.Exists(stored));
    }

    [Fact]
    public async Task Sweep_with_nothing_referenced_removes_every_old_file()
    {
        var a = (await store.AddAsync(Png(50, 50, new SKColor(1, 1, 1)), CancellationToken.None))!;
        var b = (await store.AddAsync(Png(50, 50, new SKColor(2, 2, 2)), CancellationToken.None))!;
        foreach (var path in new[] { a, b }) File.SetLastWriteTimeUtc(store.Resolve(path)!, DateTime.UtcNow.AddDays(-45));

        Assert.Equal(2, store.Sweep(new HashSet<string>(), DateTime.UtcNow.AddDays(-30)));
        Assert.Empty(FilesInFolder());
    }

    [Fact]
    public void Sweep_of_a_missing_folder_returns_zero()
    {
        Assert.False(Directory.Exists(FolderPath()));

        Assert.Equal(0, store.Sweep(new HashSet<string>(), DateTime.UtcNow));
    }
}
