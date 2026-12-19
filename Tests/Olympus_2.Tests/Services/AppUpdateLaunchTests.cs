using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Services;
using Xunit;
using FakeBackend = Olympus_2.Tests.Services.AppUpdaterTests.FakeBackend;

namespace Olympus_2.Tests.Services;

/// <summary>The launch update: a newer version on the feed installs before the main window, with no clicks.</summary>
public class AppUpdateLaunchTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task A_newer_version_on_the_feed_is_offered_at_start()
    {
        var backend = new FakeBackend { FeedVersion = "2.90.0" };

        var offer = await AppUpdateLaunch.CheckAsync(backend, Timeout);

        Assert.Equal("2.90.0", offer?.Version);
        Assert.Equal(1, backend.Checks);
    }

    [Fact]
    public async Task Up_to_date_offers_nothing()
    {
        var answered = 0;
        Assert.Null(await AppUpdateLaunch.CheckAsync(new FakeBackend(), Timeout, () => answered++));
        Assert.Equal(1, answered);   // the feed answered: the launch check may rest for an hour
    }

    [Fact]
    public async Task A_dev_build_never_asks_the_feed()
    {
        var backend = new FakeBackend { IsInstalled = false, FeedVersion = "2.90.0" };

        var answered = 0;
        Assert.Null(await AppUpdateLaunch.CheckAsync(backend, Timeout, () => answered++));
        Assert.Equal(0, backend.Checks);
        Assert.Equal(0, answered);   // a dev build leaves no stamp for the installed copy
    }

    [Fact]
    public async Task An_unreachable_feed_lets_Olympus_start()
    {
        var backend = new FakeBackend { FeedVersion = "2.90.0", CheckFails = new System.Net.Http.HttpRequestException("offline") };
        var answered = 0;

        Assert.Null(await AppUpdateLaunch.CheckAsync(backend, Timeout, () => answered++));
        Assert.Equal(0, answered);
    }

    [Fact]
    public async Task A_feed_that_does_not_answer_holds_up_the_start_no_longer_than_the_timeout()
    {
        var backend = new FakeBackend { FeedVersion = "2.90.0", CheckHangs = new TaskCompletionSource() };
        var watch = Stopwatch.StartNew();

        var answered = 0;
        var offer = await AppUpdateLaunch.CheckAsync(backend, TimeSpan.FromMilliseconds(200), () => answered++);

        Assert.Null(offer);
        Assert.Equal(0, answered);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"waited {watch.Elapsed}");
        backend.CheckHangs.SetResult();   // the late answer is dropped without an unobserved error
    }

    [Fact]
    public async Task The_launch_update_downloads_with_progress_then_installs_and_restarts()
    {
        var backend = new FakeBackend { FeedVersion = "2.90.0" };
        var offer = new AppUpdateOffer("2.90.0", "2.90.0");
        var progress = -1;

        var outcome = await AppUpdateLaunch.InstallAsync(backend, offer, p => progress = p, TestContext.Current.CancellationToken);

        Assert.Equal(LaunchUpdateOutcome.Restarting, outcome);
        Assert.Equal(["2.90.0"], backend.DownloadedVersions);
        Assert.Equal(["2.90.0"], backend.AppliedNow);
        Assert.Equal(50, progress);
        Assert.Empty(backend.Applied);   // not the install-on-exit path
    }

    [Fact]
    public async Task A_failed_download_starts_Olympus_as_it_is()
    {
        var backend = new FakeBackend { DownloadFails = new System.IO.IOException("disk full") };

        var outcome = await AppUpdateLaunch.InstallAsync(backend, new AppUpdateOffer("2.90.0", "2.90.0"), null,
            TestContext.Current.CancellationToken);

        Assert.Equal(LaunchUpdateOutcome.Failed, outcome);
        Assert.Empty(backend.AppliedNow);
    }

    [Fact]
    public async Task A_failed_install_starts_Olympus_as_it_is()
    {
        var backend = new FakeBackend { ApplyFails = new InvalidOperationException("locked") };

        var outcome = await AppUpdateLaunch.InstallAsync(backend, new AppUpdateOffer("2.90.0", "2.90.0"), null,
            TestContext.Current.CancellationToken);

        Assert.Equal(LaunchUpdateOutcome.Failed, outcome);
    }

    [Fact]
    public async Task Skipping_stops_the_download_and_installs_nothing()
    {
        var backend = new FakeBackend { HoldDownload = new TaskCompletionSource() };
        using var cancel = new CancellationTokenSource();

        var install = AppUpdateLaunch.InstallAsync(backend, new AppUpdateOffer("2.90.0", "2.90.0"), null, cancel.Token);
        cancel.Cancel();

        Assert.Equal(LaunchUpdateOutcome.Skipped, await install);
        Assert.Empty(backend.AppliedNow);
    }

    [Fact]
    public async Task A_download_that_finishes_after_a_skip_installs_nothing()
    {
        var backend = new FakeBackend();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        var outcome = await AppUpdateLaunch.InstallAsync(backend, new AppUpdateOffer("2.90.0", "2.90.0"), null, cancel.Token);

        Assert.Equal(LaunchUpdateOutcome.Skipped, outcome);
        Assert.Empty(backend.AppliedNow);
    }

    [Fact]
    public void The_start_waits_for_the_feed_a_few_seconds_at_most()
    {
        Assert.True(AppUpdateLaunch.CheckTimeout <= TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void A_start_within_the_hour_of_a_check_that_found_nothing_skips_the_check()
    {
        var stamp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"olympus-launch-check-{Guid.NewGuid():N}.txt");
        try
        {
            var now = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
            Assert.False(AppUpdateLaunch.CheckedRecently(stamp, now));   // never checked

            AppUpdateLaunch.MarkChecked(stamp, now);
            Assert.True(AppUpdateLaunch.CheckedRecently(stamp, now.AddMinutes(59)));
            Assert.False(AppUpdateLaunch.CheckedRecently(stamp, now.AddMinutes(61)));   // an hour on: check again
            Assert.False(AppUpdateLaunch.CheckedRecently(stamp, now.AddMinutes(-5)));   // a clock turned back: check

            System.IO.File.WriteAllText(stamp, "not a time");
            Assert.False(AppUpdateLaunch.CheckedRecently(stamp, now));
        }
        finally
        {
            System.IO.File.Delete(stamp);
        }
    }
}
