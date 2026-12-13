using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

/// <summary>In-app updates (D340): the updater's check, download, ready and install-on-exit steps, on a fake backend.</summary>
public class AppUpdaterTests
{
    /// <summary>Stands in for Velopack: the feed's newest version, a download that can fail, and what the exit asked for.</summary>
    internal sealed class FakeBackend : IAppUpdateBackend
    {
        public bool IsInstalled { get; init; } = true;
        public AppUpdateOffer? Downloaded { get; init; }
        public string? FeedVersion { get; set; }
        public Exception? CheckFails { get; set; }
        public Exception? DownloadFails { get; set; }
        public TaskCompletionSource? HoldDownload { get; set; }
        public TaskCompletionSource? CheckHangs { get; set; }
        public int Checks { get; private set; }
        public List<string> DownloadedVersions { get; } = [];
        public List<(string Version, bool Restart)> Applied { get; } = [];

        public async Task<AppUpdateOffer?> CheckAsync(CancellationToken cancel)
        {
            Checks++;
            await Task.Yield();
            if (CheckHangs is not null) await CheckHangs.Task;   // like Velopack: the token is not passed on
            if (CheckFails is not null) throw CheckFails;
            return FeedVersion is null ? null : new AppUpdateOffer(FeedVersion, FeedVersion);
        }

        public async Task DownloadAsync(AppUpdateOffer offer, Action<int>? progress, CancellationToken cancel)
        {
            if (HoldDownload is not null) await HoldDownload.Task.WaitAsync(cancel);
            progress?.Invoke(50);
            if (DownloadFails is not null) throw DownloadFails;
            DownloadedVersions.Add(offer.Version);
        }

        public void ApplyAfterExit(AppUpdateOffer offer, bool restart) => Applied.Add((offer.Version, restart));

        public List<string> AppliedNow { get; } = [];
        public Exception? ApplyFails { get; set; }

        public void ApplyAndRestart(AppUpdateOffer offer)
        {
            if (ApplyFails is not null) throw ApplyFails;
            AppliedNow.Add(offer.Version);
        }
    }

    private static AppUpdater New(FakeBackend backend) => new(backend, TimeProvider.System);

    [Fact]
    public void A_copy_that_was_not_installed_never_checks_or_installs()
    {
        var backend = new FakeBackend { IsInstalled = false, FeedVersion = "9.0.0" };
        var updater = New(backend);

        Assert.Equal(AppUpdateState.NotInstalled, updater.State);
        updater.Start(TimeSpan.Zero, TimeSpan.FromHours(4));
        Assert.True(updater.CheckNowAsync(TestContext.Current.CancellationToken).IsCompletedSuccessfully);
        Assert.Equal(0, backend.Checks);
        Assert.False(updater.ApplyOnExit());
        Assert.Empty(backend.Applied);
        Assert.Contains("not installed with the Olympus installer", updater.StatusText);
    }

    [Fact]
    public async Task Up_to_date_stays_idle_and_says_when_it_last_checked()
    {
        var backend = new FakeBackend();
        var updater = New(backend);
        var changes = 0;
        updater.Changed += () => changes++;

        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AppUpdateState.Idle, updater.State);
        Assert.NotNull(updater.LastChecked);
        Assert.StartsWith("Olympus is up to date. Last checked at", updater.StatusText);
        Assert.Equal(2, changes);   // Checking, then Idle
        Assert.False(updater.ApplyOnExit());
    }

    [Fact]
    public async Task A_newer_version_downloads_says_it_is_ready_and_installs_on_exit_without_a_restart()
    {
        var backend = new FakeBackend { FeedVersion = "2.89.0" };
        var updater = New(backend);
        var ready = new List<string>();
        updater.Ready += ready.Add;

        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AppUpdateState.Ready, updater.State);
        Assert.Equal("2.89.0", updater.ReadyVersion);
        Assert.Equal(["2.89.0"], backend.DownloadedVersions);
        Assert.Equal(["2.89.0"], ready);
        Assert.Equal("Olympus 2.89.0 is ready. Restart Olympus to use it, or it installs when you exit.", updater.StatusText);

        Assert.True(updater.ApplyOnExit());
        Assert.Equal([("2.89.0", false)], backend.Applied);
        Assert.False(updater.ApplyOnExit());   // once only
        Assert.Single(backend.Applied);
    }

    [Fact]
    public async Task Restart_Now_installs_on_exit_and_starts_Olympus_again()
    {
        var backend = new FakeBackend { FeedVersion = "2.89.0" };
        var updater = New(backend);
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        updater.RestartAfterExit = true;

        Assert.True(updater.ApplyOnExit());
        Assert.Equal([("2.89.0", true)], backend.Applied);
    }

    [Fact]
    public async Task The_same_version_is_not_downloaded_or_announced_twice()
    {
        var backend = new FakeBackend { FeedVersion = "2.89.0" };
        var updater = New(backend);
        var ready = 0;
        updater.Ready += _ => ready++;

        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, backend.Checks);
        Assert.Single(backend.DownloadedVersions);
        Assert.Equal(1, ready);
        Assert.Equal(AppUpdateState.Ready, updater.State);
    }

    [Fact]
    public async Task A_newer_version_after_a_ready_one_replaces_it()
    {
        var backend = new FakeBackend { FeedVersion = "2.89.0" };
        var updater = New(backend);
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        backend.FeedVersion = "2.89.1";
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal("2.89.1", updater.ReadyVersion);
        Assert.True(updater.ApplyOnExit());
        Assert.Equal([("2.89.1", false)], backend.Applied);
    }

    [Fact]
    public async Task A_failed_check_is_reported_quietly_and_the_next_check_tries_again()
    {
        var backend = new FakeBackend { CheckFails = new System.Net.Http.HttpRequestException("offline") };
        var updater = New(backend);

        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Equal(AppUpdateState.Failed, updater.State);
        Assert.Equal("Could not reach the update server. Olympus tries again later.", updater.StatusText);

        backend.CheckFails = null;
        backend.FeedVersion = "2.89.0";
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Equal(AppUpdateState.Ready, updater.State);
    }

    [Fact]
    public async Task A_failed_download_keeps_an_update_that_was_already_ready()
    {
        var backend = new FakeBackend { FeedVersion = "2.89.0" };
        var updater = New(backend);
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        backend.FeedVersion = "2.89.1";
        backend.DownloadFails = new System.IO.IOException("disk full");
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AppUpdateState.Ready, updater.State);
        Assert.Equal("2.89.0", updater.ReadyVersion);
    }

    [Fact]
    public async Task A_check_while_one_runs_does_nothing()
    {
        var hold = new TaskCompletionSource();
        var backend = new FakeBackend { FeedVersion = "2.89.0", HoldDownload = hold };
        var updater = New(backend);

        var first = updater.CheckNowAsync(TestContext.Current.CancellationToken);
        var waitUntil = DateTime.UtcNow.AddSeconds(10);
        while (updater.State != AppUpdateState.Downloading && DateTime.UtcNow < waitUntil)
            await Task.Delay(5, TestContext.Current.CancellationToken);
        Assert.Equal("Downloading Olympus 2.89.0…", updater.StatusText);
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, backend.Checks);

        hold.SetResult();
        await first;
        Assert.Equal(AppUpdateState.Ready, updater.State);
    }

    [Fact]
    public void An_update_downloaded_by_an_earlier_run_is_ready_at_start_and_installs_on_exit()
    {
        var backend = new FakeBackend { Downloaded = new AppUpdateOffer("2.89.0", "2.89.0") };
        var updater = New(backend);

        Assert.Equal(AppUpdateState.Ready, updater.State);
        Assert.Equal("2.89.0", updater.ReadyVersion);
        Assert.True(updater.ApplyOnExit());
        Assert.Equal([("2.89.0", false)], backend.Applied);
    }

    [Fact]
    public async Task No_check_starts_after_the_install_on_exit()
    {
        var backend = new FakeBackend { FeedVersion = "2.89.0" };
        var updater = New(backend);
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        updater.ApplyOnExit();

        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, backend.Checks);
    }

    [Fact]
    public void The_update_feed_is_https()
    {
        Assert.StartsWith("https://", AppUpdates.FeedUrl);
        Assert.False(AppUpdates.FeedUrl.EndsWith('/'));
    }
}
