using Olympus_2.Models.Imaging;

namespace Olympus_2.Tests.Imaging;

public class FrameCacheTests
{
    private const int MegabyteFloats = 1024 * 1024 / sizeof(float);

    private static ImageFrame Mb(int index) => new(MegabyteFloats, 1, Enumerable.Repeat((float)index, MegabyteFloats).ToArray());

    [Fact]
    public async Task Returns_loaded_frame_and_caches_it()
    {
        var calls = 0;
        using var cache = new FrameCache(5, (i, _) => { Interlocked.Increment(ref calls); return new ImageFrame(1, 1, new float[] { i }); });
        var a = await cache.GetAsync(2, CancellationToken.None);
        var b = await cache.GetAsync(2, CancellationToken.None);
        Assert.Equal(2, a!.Values[0]);
        Assert.Same(a, b);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Cache_stays_within_budget()
    {
        using var cache = new FrameCache(20, (i, _) => Mb(i), budgetBytes: 5L * 1024 * 1024, prefetch: 0);
        for (var i = 0; i < 20; i++) await cache.GetAsync(i, CancellationToken.None);
        Assert.True(cache.CachedBytes <= 5L * 1024 * 1024, $"{cache.CachedBytes} bytes cached");
    }

    [Fact]
    public async Task Evicts_farthest_from_current()
    {
        var calls = new List<int>();
        using var cache = new FrameCache(20, (i, _) => { lock (calls) calls.Add(i); return Mb(i); }, budgetBytes: 3L * 1024 * 1024 + 100, prefetch: 0);
        await cache.GetAsync(0, CancellationToken.None);
        await cache.GetAsync(10, CancellationToken.None);
        await cache.GetAsync(11, CancellationToken.None);
        await cache.GetAsync(12, CancellationToken.None);   // over budget: 0 is farthest from 12
        await cache.GetAsync(11, CancellationToken.None);   // still cached
        await cache.GetAsync(0, CancellationToken.None);    // reloaded
        Assert.Equal(new[] { 0, 10, 11, 12, 0 }, calls);
    }

    [Fact]
    public async Task Failed_load_returns_null_and_records_reason()
    {
        using var cache = new FrameCache(3, (i, _) => i == 1 ? throw new InvalidOperationException("Codec not available for JPEG 2000") : new ImageFrame(1, 1, new float[1]));
        Assert.Null(await cache.GetAsync(1, CancellationToken.None));
        Assert.Equal("Codec not available for JPEG 2000", cache.Failures[1]);
        Assert.NotNull(await cache.GetAsync(2, CancellationToken.None));
    }

    [Fact]
    public async Task Stale_load_does_not_replace_current_frame()
    {
        var latest = new LatestOnly<int>();
        var slowStarted = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var slow = latest.Run(async ct => { slowStarted.SetResult(); await release.Task; return 1; });
        await slowStarted.Task;
        var fast = latest.Run(_ => Task.FromResult(2));
        release.SetResult();
        var s = await slow;
        var f = await fast;
        Assert.False(s.IsCurrent);
        Assert.True(f.IsCurrent);
        Assert.Equal(2, f.Value);
    }
}
