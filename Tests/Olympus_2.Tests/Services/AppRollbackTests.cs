using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>Pilot update channel (B3.12) and roll back an app update (B3.13), without Velopack: a fake backend and temp folders.</summary>
public sealed class AppRollbackTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-rollback-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTime Now = new(2026, 12, 18, 9, 0, 0);

    public AppRollbackTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    /// <summary>
    /// An installed copy of <see cref="InstalledVersion"/> whose packages folder is a temp folder. Like Velopack, a download deletes
    /// every other package in that folder (<c>CleanPackagesExcept</c>) and leaves the new version's full package.
    /// </summary>
    private sealed class Backend : IAppUpdateBackend
    {
        public bool IsInstalled => true;
        public AppUpdateOffer? Downloaded => null;
        public string? InstalledVersion { get; init; } = "2.90.0";
        public string? PackagesFolder { get; init; }
        public string? FolderVersion { get; set; }
        public string? FeedVersion { get; set; }
        public List<string> Downloads { get; } = [];
        public List<string> Discarded { get; } = [];
        public List<(string Version, bool Restart)> Applied { get; } = [];

        public Task<AppUpdateOffer?> CheckAsync(CancellationToken cancel) =>
            Task.FromResult(FeedVersion is null ? null : new AppUpdateOffer(FeedVersion, FeedVersion));

        public Task<AppUpdateOffer?> CheckFolderAsync(string folder, CancellationToken cancel) =>
            Task.FromResult(FolderVersion is null ? null : new AppUpdateOffer(FolderVersion, folder));

        public Task DownloadAsync(AppUpdateOffer offer, Action<int>? progress, CancellationToken cancel)
        {
            Downloads.Add(offer.Version);
            if (PackagesFolder is { } folder && Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                File.WriteAllText(Path.Combine(folder, $"Olympus-{offer.Version}-full.nupkg"), "package " + offer.Version);
            }

            return Task.CompletedTask;
        }

        public void ApplyAndRestart(AppUpdateOffer offer) => Applied.Add((offer.Version, true));
        public void ApplyAfterExit(AppUpdateOffer offer, bool restart) => Applied.Add((offer.Version, restart));
        public void Discard(AppUpdateOffer offer) => Discarded.Add(offer.Version);
    }

    private string Packages(params string[] files)
    {
        var dir = Path.Combine(_root, "packages");
        Directory.CreateDirectory(dir);
        foreach (var file in files) File.WriteAllText(Path.Combine(dir, file), "package " + file);
        return dir;
    }

    private string Kept => Path.Combine(_root, "previous");
    private string Practice => Path.Combine(_root, "practice");

    private RollbackPoint? KeepPackage(IAppUpdateBackend backend, string newVersion = "2.91.0") =>
        AppRollback.KeepPackage(backend, newVersion, Now, Kept, ["win", "win-pilot"]);

    private RollbackPoint? KeepSnapshot(string newVersion = "2.91.0", bool snapshot = true) =>
        AppRollback.KeepSnapshot(newVersion, Now.AddHours(2), Kept, Practice, path =>
        {
            if (!snapshot) return false;
            File.WriteAllText(path, "database");
            return true;
        });

    /// <summary>The updater as the app wires it, on <paramref name="backend"/> and the temp folders.</summary>
    private AppUpdater Updater(Backend backend, Func<string?>? skip = null) => new(backend, TimeProvider.System, skip)
    {
        BeforeDownload = offer => KeepPackage(backend, offer.Version),
        BeforeApply = offer => KeepSnapshot(offer.Version),
    };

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
    public void Update_settings_are_per_computer_save_and_load_and_a_broken_file_gives_the_defaults()
    {
        // Tests fix the data folder (OLYMPUS_DATA_DIR): one practice, so the computer's folder is inside it, not beside practices.
        Assert.Equal(Path.Combine(GlobalConfig.appFolder, "AppUpdates"), AppUpdateSettings.ComputerFolder);
        Assert.StartsWith(AppUpdateSettings.ComputerFolder, AppRollback.Folder);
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
        Assert.Null(await AppUpdateLaunch.CheckAsync(backend, TimeSpan.FromSeconds(3), skipVersion: "2.91.0"));

        backend.FeedVersion = "2.91.1";   // a newer one installs as usual
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Equal("2.91.1", updater.ReadyVersion);
        Assert.Equal("2.91.1", (await AppUpdateLaunch.CheckAsync(backend, TimeSpan.FromSeconds(3), skipVersion: "2.91.0"))?.Version);
    }

    [Fact]
    public async Task The_installed_package_is_kept_before_the_download_deletes_it_and_the_snapshot_is_taken_at_the_install()
    {
        var backend = new Backend { FeedVersion = "2.91.0", PackagesFolder = Packages("Olympus-2.90.0-full.nupkg") };
        var updater = Updater(backend);

        await updater.CheckNowAsync(TestContext.Current.CancellationToken);

        Assert.False(File.Exists(Path.Combine(backend.PackagesFolder!, "Olympus-2.90.0-full.nupkg")));   // the download deleted it
        Assert.Null(AppRollback.Load("2.90.0", Kept));   // nothing to go back to until 2.91.0 runs
        var point = AppRollback.Load("2.91.0", Kept);
        Assert.NotNull(point);
        Assert.Equal("package Olympus-2.90.0-full.nupkg", File.ReadAllText(point.PackageFile));
        Assert.False(point.HasDatabase);   // not yet: the snapshot is taken when the update installs

        Assert.True(updater.ApplyOnExit());
        point = AppRollback.Load("2.91.0", Kept)!;
        Assert.True(point.HasDatabase);
        Assert.Equal(Practice, point.DataFolder);
        Assert.Equal(Now.AddHours(2), point.SnapshotAt);
        Assert.True(point.CanRestoreIn(Practice));
        Assert.False(point.CanRestoreIn(Path.Combine(_root, "other practice")));
    }

    [Fact]
    public async Task At_launch_the_package_is_kept_before_the_download_and_a_failed_keep_never_stops_the_update()
    {
        var backend = new Backend { PackagesFolder = Packages("Olympus-2.90.0-full.nupkg") };
        var outcome = await AppUpdateLaunch.InstallAsync(backend, new AppUpdateOffer("2.91.0", "x"), null,
            TestContext.Current.CancellationToken, offer => KeepSnapshot(offer.Version), offer => KeepPackage(backend, offer.Version));

        Assert.Equal(LaunchUpdateOutcome.Restarting, outcome);
        Assert.True(AppRollback.Load("2.91.0", Kept)!.HasDatabase);

        outcome = await AppUpdateLaunch.InstallAsync(backend, new AppUpdateOffer("2.92.0", "x"), null,
            TestContext.Current.CancellationToken, _ => throw new IOException("disk full"), _ => throw new IOException("disk full"));
        Assert.Equal(LaunchUpdateOutcome.Restarting, outcome);
    }

    [Fact]
    public void Keeping_writes_a_feed_index_for_the_package_and_a_second_update_before_a_restart_keeps_the_same_version()
    {
        var backend = new Backend
        {
            PackagesFolder = Packages("Olympus-2.89.0-full.nupkg", "Olympus-2.90.0-full.nupkg", "Olympus-2.90.0-delta.nupkg"),
        };

        var point = KeepPackage(backend);

        Assert.NotNull(point);
        Assert.Equal(("2.90.0", "2.91.0"), (point.PreviousVersion, point.UpdatedTo));
        Assert.Equal("Olympus-2.90.0-full.nupkg", Path.GetFileName(point.PackageFile));
        using (var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(Kept, "releases.win-pilot.json"))))
        {
            var asset = index.RootElement.GetProperty("Assets")[0];
            Assert.Equal("Olympus", asset.GetProperty("PackageId").GetString());
            Assert.Equal("2.90.0", asset.GetProperty("Version").GetString());
            Assert.Equal("Full", asset.GetProperty("Type").GetString());
            Assert.Equal(new FileInfo(point.PackageFile).Length, asset.GetProperty("Size").GetInt64());
            Assert.Equal(64, asset.GetProperty("SHA256").GetString()!.Length);
        }

        Assert.True(File.Exists(Path.Combine(Kept, "releases.win.json")));

        // The first download deleted the installed package; a newer version found before the restart keeps what was kept.
        foreach (var file in Directory.GetFiles(backend.PackagesFolder!)) File.Delete(file);
        var again = KeepPackage(backend, "2.92.0");
        Assert.Equal(("2.90.0", "2.92.0"), (again!.PreviousVersion, again.UpdatedTo));
        Assert.True(File.Exists(again.PackageFile));
        Assert.Null(KeepSnapshot("2.91.0"));   // the snapshot goes with the version that installs
    }

    [Fact]
    public void Nothing_is_kept_without_a_package_and_a_stale_point_is_ignored()
    {
        Assert.Null(KeepPackage(new Backend { InstalledVersion = "2.95.0", PackagesFolder = Packages() }));
        Assert.Null(KeepPackage(new Backend { InstalledVersion = null, PackagesFolder = Packages() }));
        Assert.Null(AppRollback.FindFullPackage(Packages("Olympus-2.90.10-full.nupkg"), "2.90.1"));
        Assert.Equal("Olympus-2.90.0-win-pilot-full.nupkg",
            Path.GetFileName(AppRollback.FindFullPackage(Packages("Olympus-2.90.0-win-pilot-full.nupkg"), "2.90.0")));

        KeepPackage(new Backend { PackagesFolder = Packages("Olympus-2.90.0-full.nupkg") });
        Assert.NotNull(AppRollback.Load("2.91.0", Kept));
        Assert.Null(AppRollback.Load("2.90.0", Kept));   // the update never installed: nothing to go back to
    }

    [Fact]
    public async Task Roll_back_marks_the_point_pending_skips_the_newer_version_and_installs_the_old_one_on_restart()
    {
        KeepPackage(new Backend { InstalledVersion = "2.91.0", PackagesFolder = Packages("Olympus-2.91.0-full.nupkg") }, "2.92.0");
        KeepSnapshot("2.92.0");
        var installed = new Backend { InstalledVersion = "2.92.0", FolderVersion = "2.91.0" };
        var updater = new AppUpdater(installed, TimeProvider.System) { BeforeApply = _ => throw new InvalidOperationException("not for a roll back") };
        string? skipped = null;

        var failure = await AppRollback.RollBackAsync(installed, updater, restoreDatabase: true, v => skipped = v, Kept, Practice,
            TestContext.Current.CancellationToken);

        Assert.Null(failure);
        Assert.Equal("2.92.0", skipped);
        Assert.Equal(["2.91.0"], installed.Downloads);
        Assert.True(updater.IsRollingBack);
        Assert.Contains("previous version", updater.StatusText);
        var pending = AppRollback.Load("2.92.0", Kept)!;
        Assert.True(pending.Pending);
        Assert.True(pending.RestoreDatabase);
        Assert.Equal("No previous version is kept on this computer.",   // not twice
            await AppRollback.RollBackAsync(installed, updater, true, _ => { }, Kept, Practice, TestContext.Current.CancellationToken));

        installed.FeedVersion = "2.93.0";
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);   // no check replaces the roll back
        Assert.Equal("2.91.0", updater.ReadyVersion);
        Assert.True(updater.ApplyOnExit());
        Assert.Equal([("2.91.0", true)], installed.Applied);
    }

    [Fact]
    public async Task The_older_versions_first_start_restores_the_snapshot_and_forgets_the_point()
    {
        KeepPackage(new Backend { InstalledVersion = "2.91.0", PackagesFolder = Packages("Olympus-2.91.0-full.nupkg") }, "2.92.0");
        KeepSnapshot("2.92.0");
        var installed = new Backend { InstalledVersion = "2.92.0", FolderVersion = "2.91.0" };
        await AppRollback.RollBackAsync(installed, new AppUpdater(installed, TimeProvider.System), true, _ => { }, Kept, Practice,
            TestContext.Current.CancellationToken);
        var restored = new List<string>();

        // Another practice opens first: its database is not replaced with this one's snapshot.
        Assert.Contains("rolled back to Olympus 2.91.0", AppRollback.FinishAtStart("2.91.0", new AppUpdateSettings(), Now, Kept,
            Path.Combine(_root, "other practice"), (path, _) => restored.Add(path)));
        Assert.Empty(restored);
        Assert.False(Directory.Exists(Kept));
    }

    [Fact]
    public async Task A_roll_back_whose_restart_did_not_finish_is_offered_again_and_the_newer_version_is_not_skipped()
    {
        KeepPackage(new Backend { InstalledVersion = "2.91.0", PackagesFolder = Packages("Olympus-2.91.0-full.nupkg") }, "2.92.0");
        KeepSnapshot("2.92.0");
        var installed = new Backend { InstalledVersion = "2.92.0", FolderVersion = "2.91.0" };
        var settings = new AppUpdateSettings();
        await AppRollback.RollBackAsync(installed, new AppUpdater(installed, TimeProvider.System), true, v => settings.SkipVersion = v,
            Kept, Practice, TestContext.Current.CancellationToken);
        var restored = new List<string>();
        var saves = 0;

        Assert.Contains("did not finish", AppRollback.FinishAtStart("2.92.0", settings, Now, Kept, Practice,
            (path, _) => restored.Add(path), _ => ++saves > 0));

        Assert.Empty(restored);
        Assert.Null(settings.SkipVersion);
        Assert.Equal(1, saves);
        Assert.False(AppRollback.Load("2.92.0", Kept)!.Pending);

        // Now it finishes: the older version starts in the same practice and restores the snapshot.
        await AppRollback.RollBackAsync(installed, new AppUpdater(installed, TimeProvider.System), true, _ => { }, Kept, Practice,
            TestContext.Current.CancellationToken);
        AppRollback.FinishAtStart("2.91.0", settings, Now, Kept, Practice, (path, _) => restored.Add(path));
        Assert.Equal([Path.Combine(Practice, "Updates", AppRollback.DatabaseFileName)], restored);
        Assert.Null(AppRollback.FinishAtStart("2.91.0", settings, Now, Kept, Practice, (path, _) => restored.Add(path)));
    }

    [Fact]
    public async Task A_roll_back_that_cannot_read_the_kept_version_changes_nothing()
    {
        KeepPackage(new Backend { PackagesFolder = Packages("Olympus-2.90.0-full.nupkg") });
        var installed = new Backend { InstalledVersion = "2.91.0", FolderVersion = "2.88.0" };
        var updater = new AppUpdater(installed, TimeProvider.System);

        var failure = await AppRollback.RollBackAsync(installed, updater, true, _ => Assert.Fail("skipped"), Kept, Practice,
            TestContext.Current.CancellationToken);

        Assert.Equal("Olympus 2.90.0 could not be read from the kept files.", failure);
        Assert.False(updater.IsRollingBack);
        Assert.False(AppRollback.Load("2.91.0", Kept)!.Pending);
    }

    [Fact]
    public async Task A_change_of_channel_drops_a_downloaded_update_the_new_channel_does_not_offer()
    {
        var backend = new Backend { FeedVersion = "2.91.0" };
        var updater = new AppUpdater(backend, TimeProvider.System);
        await updater.CheckNowAsync(TestContext.Current.CancellationToken);
        Assert.Equal("2.91.0", updater.ReadyVersion);

        await updater.ChannelChangedAsync(TestContext.Current.CancellationToken);   // the new channel has it too: kept
        Assert.Equal("2.91.0", updater.ReadyVersion);
        Assert.Empty(backend.Discarded);

        backend.FeedVersion = null;   // back on Everyone, which is older
        await updater.ChannelChangedAsync(TestContext.Current.CancellationToken);
        Assert.Null(updater.ReadyVersion);
        Assert.Equal(AppUpdateState.Idle, updater.State);
        Assert.Equal(["2.91.0"], backend.Discarded);
        Assert.False(updater.ApplyOnExit());
    }
}
