using Olympus_2.Models.Imaging;

namespace Olympus_2.Tests.Imaging;

public class LatestOnlyTests
{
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
