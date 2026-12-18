using System.Text.Json;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>Pilot update channel (B3.12) and roll back an app update (B3.13), without Velopack: a fake backend and temp folders.</summary>
public sealed class AppRollbackTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-rollback-" + Guid.NewGuid().ToString("N"));

    public AppRollbackTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    /// <summary>An installed copy of <see cref="InstalledVersion"/> whose packages folder and kept folder are temp folders.</summary>
    private sealed class Backend : IAppUpdateBackend
    {
        public bool IsInstalled => true;
        public AppUpdateOffer? Downloaded => null;
        public string? InstalledVersion { get; init; } = "2.90.0";
        public string? PackagesFolder { get; init; }
        public string? FolderVersion { get; set; }
        public string? FeedVersion { get; set; }
        public List<string> Downloads { get; } = [];
        public List<(string Version, bool Restart)> Applied { get; } = [];
        public List<string?> Channels { get; } = [];

        public Task<AppUpdateOffer?> CheckAsync(CancellationToken cancel) =>
            Task.FromResult(FeedVersion is null ? null : new AppUpdateOffer(FeedVersion, FeedVersion));

        public Task<AppUpdateOffer?> CheckFolderAsync(string folder, CancellationToken cancel) =>
            Task.FromResult(FolderVersion is null ? null : new AppUpdateOffer(FolderVersion, folder));

        public Task DownloadAsync(AppUpdateOffer offer, Action<int>? progress, CancellationToken cancel)
        {
            Downloads.Add(offer.Version);
            return Task.CompletedTask;
        }

        public void ApplyAndRestart(AppUpdateOffer offer) => Applied.Add((offer.Version, true));
        public void ApplyAfterExit(AppUpdateOffer offer, bool restart) => Applied.Add((offer.Version, restart));
        public void UseChannel(string? channel) => Channels.Add(channel);
    }

    private string Packages(params string[] files)
    {
        var dir = Path.Combine(_root, "packages");
        Directory.CreateDirectory(dir);
        foreach (var file in files) File.WriteAllText(Path.Combine(dir, file), "package " + file);
        return dir;
    }

    private string Kept => Path.Combine(_root, "previous");

    private RollbackPoint? Keep(Backend backend, string newVersion = "2.91.0", bool snapshot = true) =>
        AppRollback.KeepPrevious(backend, newVersion, new DateTime(2026, 12, 18, 9, 0, 0), Kept, ["win", "win-pilot"],
            path =>
            {
                if (!snapshot) return false;
                File.WriteAllText(path, "database");
                return true;
            });

    [Fact]
    public void Channel_names_follow_the_release_scripts()
    {
        Assert.Equal("win", AppUpdateSettings.ChannelName(AppUpdateChannel.Everyone, windows: true, mac: false));
        Assert.Equal("win-pilot", AppUpdateSettings.ChannelName(AppUpdateChannel.Pilot, windows: true, mac: false));
        Assert.Equal("osx", AppUpdateSettings.ChannelName(AppUpdateChannel.Everyone, windows: false, mac: true));
        Assert.Equal("osx-pilot", AppUpdateSettings.ChannelName(AppUpdateChannel.Pilot, windows: false, mac: true));
        Assert.Null(AppUpdateSettings.ChannelName(AppUpdateChannel.Pilot, windows: false, mac: false));
    }

    [Fact]
    public void Update_settings_save_and_load_and_a_broken_file_gives_the_defaults()
    {
        Assert.Equal(AppUpdateChannel.Everyone, AppUpdateSettings.Load(_root).Channel);
        Assert.True(new AppUpdateSettings { Channel = AppUpdateChannel.Pilot, SkipVersion = "2.91.0" }.Save(_root));
        var loaded = AppUpdateSettings.Load(_root);
        Assert.Equal(AppUpdateChannel.Pilot, loaded.Channel);
        Assert.Equal("2.91.0", loaded.SkipVersion);
        Assert.Contains("\"Pilot\"", File.ReadAllText(AppUpdateSettings.PathIn(_root)));

        File.WriteAllText(AppUpdateSettings.PathIn(_root), "{ not json");
        Assert.Equal(AppUpdateChannel.Everyone, AppUpdateSettings.Load(_root).Channel);
    }

    [Fact]
    public async Task The_rolled_back_version_is_skipped_by_the_background_check_and_at_launch()
    {
        var backend = new Backend { FeedVersion = "2.91.0" };
        var updater = new AppUpdater(backend, TimeProvider.System, () => "2.91.0");

        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AppUpdateState.Idle, updater.State);
        Assert.Empty(backend.Downloads);
        Assert.Null(await AppUpdateLaunch.CheckAsync(backend, TimeSpan.FromSeconds(3), "2.91.0"));

        backend.FeedVersion = "2.91.1";   // a newer one installs as usual
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Equal("2.91.1", updater.ReadyVersion);
        Assert.Equal("2.91.1", (await AppUpdateLaunch.CheckAsync(backend, TimeSpan.FromSeconds(3), "2.91.0"))?.Version);
    }

    [Fact]
    public async Task Before_an_update_installs_on_exit_or_at_launch_the_installed_version_is_kept()
    {
        var backend = new Backend { FeedVersion = "2.91.0" };
        var kept = new List<string>();
        var updater = new AppUpdater(backend, TimeProvider.System) { BeforeApply = offer => kept.Add(offer.Version) };
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.True(updater.ApplyOnExit());
        Assert.Equal(["2.91.0"], kept);

        var outcome = await AppUpdateLaunch.InstallAsync(backend, new AppUpdateOffer("2.92.0", "x"), null,
            TestContext.Current.CancellationToken, offer => throw new IOException("disk full " + offer.Version));
        Assert.Equal(LaunchUpdateOutcome.Restarting, outcome);   // a failed keep never stops the update
    }

    [Fact]
    public void Keeping_copies_the_installed_full_package_writes_a_feed_index_and_a_snapshot()
    {
        var backend = new Backend
        {
            PackagesFolder = Packages("Olympus-2.89.0-full.nupkg", "Olympus-2.90.0-full.nupkg", "Olympus-2.90.0-delta.nupkg"),
        };

        var point = Keep(backend);

        Assert.NotNull(point);
        Assert.Equal("2.90.0", point.PreviousVersion);
        Assert.Equal("2.91.0", point.UpdatedTo);
        Assert.Equal("Olympus-2.90.0-full.nupkg", Path.GetFileName(point.PackageFile));
        Assert.True(point.HasDatabase);
        using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(Kept, "releases.win-pilot.json")));
        var asset = index.RootElement.GetProperty("Assets")[0];
        Assert.Equal("Olympus", asset.GetProperty("PackageId").GetString());
        Assert.Equal("2.90.0", asset.GetProperty("Version").GetString());
        Assert.Equal("Full", asset.GetProperty("Type").GetString());
        Assert.Equal(new FileInfo(point.PackageFile).Length, asset.GetProperty("Size").GetInt64());
        Assert.Equal(64, asset.GetProperty("SHA256").GetString()!.Length);
        Assert.True(File.Exists(Path.Combine(Kept, "releases.win.json")));
        Assert.Equal(point, AppRollback.Load(Kept));
    }

    [Fact]
    public void A_later_update_replaces_the_kept_version_and_nothing_is_kept_without_a_package()
    {
        var backend = new Backend { PackagesFolder = Packages("Olympus-2.90.0-win-pilot-full.nupkg") };
        Assert.Equal("Olympus-2.90.0-win-pilot-full.nupkg", Path.GetFileName(Keep(backend)!.PackageFile));

        var next = new Backend { InstalledVersion = "2.91.0", PackagesFolder = Packages("Olympus-2.91.0-full.nupkg") };
        var point = Keep(next, "2.92.0", snapshot: false);
        Assert.Equal("2.91.0", point!.PreviousVersion);
        Assert.False(point.HasDatabase);
        Assert.Single(Directory.GetFiles(Kept, "*.nupkg"));

        Assert.Null(Keep(new Backend { InstalledVersion = "2.95.0", PackagesFolder = Packages() }));
        Assert.Null(Keep(new Backend { InstalledVersion = null, PackagesFolder = Packages() }));
        Assert.Null(AppRollback.FindFullPackage(Packages("Olympus-2.90.10-full.nupkg"), "2.90.1"));
    }

    [Fact]
    public async Task Roll_back_restores_the_snapshot_skips_the_newer_version_and_installs_the_old_one_on_restart()
    {
        var backend = new Backend { InstalledVersion = "2.91.0", PackagesFolder = Packages("Olympus-2.91.0-full.nupkg") };
        Keep(backend, "2.92.0");
        var installed = new Backend { InstalledVersion = "2.92.0", FolderVersion = "2.91.0" };
        var updater = new AppUpdater(installed, TimeProvider.System) { BeforeApply = _ => throw new InvalidOperationException("not for a roll back") };
        string? skipped = null;
        string? restored = null;

        var failure = await AppRollback.RollBackAsync(installed, updater, restoreDatabase: true, DateTime.Now, v => skipped = v, Kept,
            path => restored = path, TestContext.Current.CancellationToken);

        Assert.Null(failure);
        Assert.Equal("2.92.0", skipped);
        Assert.Equal(Path.Combine(Kept, AppRollback.DatabaseFileName), restored);
        Assert.Equal(["2.91.0"], installed.Downloads);
        Assert.True(updater.IsRollingBack);
        Assert.Equal(AppUpdateState.Ready, updater.State);
        Assert.Contains("previous version", updater.StatusText);
        Assert.Null(AppRollback.Load(Kept));   // offered once

        installed.FeedVersion = "2.93.0";
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);   // no check replaces the roll back
        Assert.Equal("2.91.0", updater.ReadyVersion);
        Assert.True(updater.ApplyOnExit());
        Assert.Equal([("2.91.0", true)], installed.Applied);
    }

    [Fact]
    public async Task A_roll_back_that_cannot_read_the_kept_version_changes_nothing()
    {
        Keep(new Backend { PackagesFolder = Packages("Olympus-2.90.0-full.nupkg") });
        var installed = new Backend { InstalledVersion = "2.91.0", FolderVersion = "2.88.0" };
        var updater = new AppUpdater(installed, TimeProvider.System);
        var restores = 0;

        var failure = await AppRollback.RollBackAsync(installed, updater, true, DateTime.Now, _ => Assert.Fail("skipped"), Kept,
            _ => restores++, TestContext.Current.CancellationToken);

        Assert.Equal("Olympus 2.90.0 could not be read from the kept files.", failure);
        Assert.Equal(0, restores);
        Assert.False(updater.IsRollingBack);
        Assert.NotNull(AppRollback.Load(Kept));
        Assert.Equal("No previous version is kept on this computer.",
            await AppRollback.RollBackAsync(installed, updater, true, DateTime.Now, _ => { }, Path.Combine(_root, "none"), cancel: TestContext.Current.CancellationToken));
    }
}
