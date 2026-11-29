using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

public class PhotoLoaderTests
{
    private static string WritePng(int width)
    {
        var dir = Path.Combine(GlobalConfig.assetsRoot, "PhotoLoader");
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

    [AvaloniaFact]
    public async Task PhotoLoader_decodes_off_the_ui_thread_and_returns_the_bitmap_on_it()
    {
        PhotoLoader.Clear();
        var path = WritePng(800);
        var uiThread = Environment.CurrentManagedThreadId;
        var decodeThread = -1;
        PhotoLoader.DecodeObserver = p => { if (p == path) decodeThread = Environment.CurrentManagedThreadId; };
        try
        {
            var bmp = await PhotoLoader.LoadAsync(path, 200);
            Assert.NotNull(bmp);
            Assert.NotEqual(-1, decodeThread);
            Assert.NotEqual(uiThread, decodeThread);
            Assert.Equal(uiThread, Environment.CurrentManagedThreadId);
        }
        finally { PhotoLoader.DecodeObserver = null; File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_runs_at_most_two_decodes_at_once()
    {
        PhotoLoader.Clear();
        var paths = Enumerable.Range(0, 6).Select(_ => WritePng(800)).ToList();
        var set = new HashSet<string>(paths);
        int running = 0, peak = 0;
        PhotoLoader.DecodeObserver = p =>
        {
            if (!set.Contains(p)) return;
            var now = Interlocked.Increment(ref running);
            int seen;
            while (now > (seen = Volatile.Read(ref peak)) && Interlocked.CompareExchange(ref peak, now, seen) != seen) { }
            Thread.Sleep(80);
            Interlocked.Decrement(ref running);
        };
        try
        {
            var all = await Task.WhenAll(paths.Select(p => PhotoLoader.LoadAsync(p, 200)));
            Assert.All(all, x => Assert.NotNull(x));
            Assert.Equal(PhotoLoader.MaxConcurrentDecodes, peak);
            Assert.Equal(2, PhotoLoader.MaxConcurrentDecodes);
        }
        finally { PhotoLoader.DecodeObserver = null; foreach (var p in paths) File.Delete(p); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_drops_a_cancelled_request_without_decoding_it()
    {
        PhotoLoader.Clear();
        var paths = Enumerable.Range(0, 4).Select(_ => WritePng(800)).ToList();
        var decoded = new System.Collections.Concurrent.ConcurrentBag<string>();
        PhotoLoader.DecodeObserver = p => { decoded.Add(p); Thread.Sleep(100); };
        using var cts = new CancellationTokenSource();
        try
        {
            // Two fill the decode slots; the other two wait, and are cancelled while they wait.
            var busy = paths.Take(2).Select(p => PhotoLoader.LoadAsync(p, 200)).ToList();
            var stale = paths.Skip(2).Select(p => PhotoLoader.LoadAsync(p, 200, cts.Token)).ToList();
            cts.Cancel();
            Assert.All(await Task.WhenAll(stale), x => Assert.Null(x));
            Assert.All(await Task.WhenAll(busy), x => Assert.NotNull(x));
            Assert.DoesNotContain(paths[2], decoded);
            Assert.DoesNotContain(paths[3], decoded);
        }
        finally { PhotoLoader.DecodeObserver = null; foreach (var p in paths) File.Delete(p); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_gives_null_for_a_corrupt_file_without_throwing()
    {
        PhotoLoader.Clear();
        var path = Path.Combine(GlobalConfig.assetsRoot, "PhotoLoader", $"{Guid.NewGuid():N}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "this is not an image");
        try { Assert.Null(await PhotoLoader.LoadAsync(path, 200)); }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_keeps_a_full_site_picker_of_photos_cached()
    {
        PhotoLoader.Clear();
        Assert.True(PhotoLoader.MaxEntries >= 128);
        var paths = Enumerable.Range(0, 128).Select(_ => WritePng(20)).ToList();
        try
        {
            Bitmap? first = null;
            foreach (var p in paths) first ??= await PhotoLoader.LoadAsync(p, 200);
            Assert.NotNull(first);
            Assert.Same(first, await PhotoLoader.LoadAsync(paths[0], 200));   // the oldest of 128 is still cached
        }
        finally { foreach (var p in paths) File.Delete(p); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_starts_the_next_queued_decode_while_the_ui_thread_is_busy()
    {
        PhotoLoader.Clear();
        var paths = Enumerable.Range(0, 3).Select(_ => WritePng(800)).ToList();
        var set = new HashSet<string>(paths);
        var third = new ManualResetEventSlim();
        var count = 0;
        PhotoLoader.DecodeObserver = p =>
        {
            if (!set.Contains(p)) return;
            var n = Interlocked.Increment(ref count);
            if (n == 3) third.Set();
            else if (n == 1) third.Wait(TimeSpan.FromSeconds(3));   // the first decode holds its slot until the third has started
        };
        try
        {
            var loads = paths.Select(p => PhotoLoader.LoadAsync(p, 200)).ToList();
            // The UI thread is blocked here, not pumping: the second decode's slot must still be released from the pool.
            Assert.True(third.Wait(TimeSpan.FromSeconds(5)), "the third decode did not start while the UI thread was busy");
            Assert.All(await Task.WhenAll(loads), x => Assert.NotNull(x));
        }
        finally { PhotoLoader.DecodeObserver = null; foreach (var p in paths) File.Delete(p); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_keeps_a_decode_that_finishes_after_its_request_was_cancelled()
    {
        PhotoLoader.Clear();
        var path = WritePng(800);
        var decodes = 0;
        using var cts = new CancellationTokenSource();
        PhotoLoader.DecodeObserver = p => { if (p == path) { Interlocked.Increment(ref decodes); cts.Cancel(); } };
        try
        {
            Assert.Null(await PhotoLoader.LoadAsync(path, 200, cts.Token));      // cancelled mid-decode: the caller gets null
            Assert.NotNull(await PhotoLoader.LoadAsync(path, 200));              // the finished work was kept
            Assert.Equal(1, decodes);
        }
        finally { PhotoLoader.DecodeObserver = null; File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_evicts_the_least_recent_photo_when_the_byte_budget_is_exceeded()
    {
        PhotoLoader.Clear();
        Assert.Equal(160L * 1024 * 1024, PhotoLoader.MaxBytes);
        var paths = Enumerable.Range(0, 3).Select(_ => WritePng(100)).ToList();   // 100 x 4 px: 1 600 bytes each
        var saved = PhotoLoader.ByteBudget;
        PhotoLoader.ByteBudget = 3500;                                           // room for two
        try
        {
            var a = await PhotoLoader.LoadAsync(paths[0], 200);
            var b = await PhotoLoader.LoadAsync(paths[1], 200);
            Assert.Equal(3200, PhotoLoader.CachedBytes);
            await PhotoLoader.LoadAsync(paths[2], 200);                          // over budget: a goes
            Assert.Equal(3200, PhotoLoader.CachedBytes);
            Assert.Same(b, await PhotoLoader.LoadAsync(paths[1], 200));
            Assert.NotSame(a, await PhotoLoader.LoadAsync(paths[0], 200));
            Assert.True(PhotoLoader.CachedBytes <= 3500);
        }
        finally { PhotoLoader.ByteBudget = saved; PhotoLoader.Clear(); foreach (var p in paths) File.Delete(p); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_does_not_decode_a_corrupt_file_again_until_it_changes()
    {
        PhotoLoader.Clear();
        var path = Path.Combine(GlobalConfig.assetsRoot, "PhotoLoader", $"{Guid.NewGuid():N}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "this is not an image");
        var decodes = 0;
        PhotoLoader.DecodeObserver = p => { if (p == path) Interlocked.Increment(ref decodes); };
        try
        {
            Assert.Null(await PhotoLoader.LoadAsync(path, 200));
            Assert.Null(await PhotoLoader.LoadAsync(path, 200));
            Assert.Equal(1, decodes);                                            // the failure is remembered

            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(5));
            Assert.Null(await PhotoLoader.LoadAsync(path, 200));
            Assert.Equal(2, decodes);                                            // a changed file is tried again
        }
        finally { PhotoLoader.DecodeObserver = null; PhotoLoader.Clear(); File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task PhotoLoader_TryGetCached_gives_the_cached_bitmap_only_for_the_file_as_it_is_now()
    {
        PhotoLoader.Clear();
        var path = WritePng(800);
        try
        {
            Assert.Null(PhotoLoader.TryGetCached(path, 200));                    // not decoded yet: nothing is decoded here
            var loaded = await PhotoLoader.LoadAsync(path, 200);
            Assert.Same(loaded, PhotoLoader.TryGetCached(path, 200));
            Assert.Null(PhotoLoader.TryGetCached(path, 300));                    // another width
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(5));
            Assert.Null(PhotoLoader.TryGetCached(path, 200));                    // changed on disk since
            Assert.Null(PhotoLoader.TryGetCached(null, 200));
            Assert.Null(PhotoLoader.TryGetCached(Path.Combine(TestEnvironment.Root, "nope.png"), 200));
        }
        finally { File.Delete(path); }
    }
}
