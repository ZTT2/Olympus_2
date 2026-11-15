using Olympus_2.Data;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>The simulation cache and reconstruction folders (SimulationStore), in a throw-away data folder.</summary>
public sealed class SimulationStoreTests : IDisposable
{
    private const string Study = "0123456789abcdef0123456789abcdef";
    private const string Recon = "fedcba9876543210fedcba9876543210";
    private const long GiB = 1024L * 1024 * 1024;

    private readonly string _root = Path.Combine(TestEnvironment.Root, "store-" + Guid.NewGuid().ToString("N"));

    private SimulationStore Store(long? free = null) => new(_root, Path.Combine(_root, "Assets"), _ => free);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void The_cache_is_beside_assets_in_the_data_folder_set_by_OLYMPUS_DATA_DIR()
    {
        var store = SimulationStore.Default;
        Assert.Equal(Path.GetFullPath(Environment.GetEnvironmentVariable("OLYMPUS_DATA_DIR")!), GlobalConfig.appFolder);
        Assert.Equal(Path.Combine(GlobalConfig.appFolder, "SimulationCache"), store.CacheRoot);
        Assert.Equal(Path.Combine(GlobalConfig.assetsRoot, "Simulation", "Studies"), store.StudiesRoot);
        // Never backed up: the asset backup copies only the Assets folder, and the cache is not inside it.
        Assert.StartsWith("..", Path.GetRelativePath(GlobalConfig.assetsRoot, store.CacheRoot));
        Assert.Equal(GlobalConfig.appFolder, Path.GetDirectoryName(store.CacheRoot));
        Assert.Equal("Simulation/Studies/" + Recon, SimulationStore.StoredReconstructionPath(Recon));
        Assert.Equal(SimulationStore.StoredReconstructionPath(Recon), GlobalConfig.ToStoredAssetPath(store.ReconstructionFolder(Recon)));
    }

    [Fact]
    public void Staged_files_move_into_place_after_the_rows_commit()
    {
        var store = Store();
        File.WriteAllText(Path.Combine(store.StagingRawFolder(Study), SimulationJobs.RawDataFileName), "projections");
        File.WriteAllText(Path.Combine(store.StagingReconstructionFolder(Study, Recon), "0001.dcm"), "dicom");
        Assert.True(store.RawDataNotOnThisComputer(Study));

        var moved = store.PublishStaged(Study);

        Assert.Equal(new[] { Recon }, moved);
        Assert.Equal("projections", File.ReadAllText(Path.Combine(store.RawDataFolder(Study), SimulationJobs.RawDataFileName)));
        Assert.Equal("dicom", File.ReadAllText(Path.Combine(store.ReconstructionFolder(Recon), "0001.dcm")));
        Assert.False(store.RawDataNotOnThisComputer(Study));
        Assert.False(Directory.Exists(Path.Combine(store.StagingRoot, Study)));
    }

    [Fact]
    public void A_reconstruction_folder_is_never_replaced()
    {
        var store = Store();
        Directory.CreateDirectory(store.ReconstructionFolder(Recon));
        File.WriteAllText(Path.Combine(store.ReconstructionFolder(Recon), "0001.dcm"), "first");
        File.WriteAllText(Path.Combine(store.StagingReconstructionFolder(Study, Recon), "0001.dcm"), "second");

        Assert.Throws<SimulationStorageException>(() => store.PublishStaged(Study));
        Assert.Equal("first", File.ReadAllText(Path.Combine(store.ReconstructionFolder(Recon), "0001.dcm")));
    }

    [Fact]
    public void The_start_up_sweep_removes_everything_left_in_staging()
    {
        var store = Store();
        store.StagingRawFolder(Study);
        store.StagingReconstructionFolder("aaaa", Recon);
        File.WriteAllText(Path.Combine(store.StagingRoot, "stray.tmp"), "x");
        Directory.CreateDirectory(store.RawDataFolder(Study));   // published raw data is not staging

        Assert.Equal(3, store.SweepStaging());
        Assert.Empty(Directory.EnumerateFileSystemEntries(store.StagingRoot));
        Assert.True(Directory.Exists(store.RawDataFolder(Study)));
        Assert.Equal(0, Store().SweepStaging());
    }

    [Fact]
    public void The_start_up_sweep_also_removes_half_written_stage_results_and_keeps_the_rest()
    {
        var store = Store();
        Directory.CreateDirectory(store.StagesRoot);
        var kept = Path.Combine(store.StagesRoot, "abc.osim");
        File.WriteAllText(kept, "result");
        File.WriteAllText(Path.Combine(store.StagesRoot, "abc.osim.0123" + DiskStageCache.TempExtension), "half");

        Assert.Equal(1, store.SweepStaging());   // there is no staging folder at all
        Assert.Equal(new[] { kept }, Directory.GetFiles(store.StagesRoot));
    }

    [Fact]
    public void Raw_data_is_on_this_computer_only_when_its_projections_file_is()
    {
        var store = Store();
        Directory.CreateDirectory(store.RawDataFolder(Study));   // an empty folder (a copy that never finished)
        Assert.True(store.RawDataNotOnThisComputer(Study));

        File.WriteAllText(Path.Combine(store.RawDataFolder(Study), SimulationJobs.RawDataFileName), "projections");
        Assert.False(store.RawDataNotOnThisComputer(Study));
    }

    [Fact]
    public void The_quota_warning_counts_the_stage_results_and_says_Clear_Cache_frees_them()
    {
        var store = Store();
        Directory.CreateDirectory(store.StagesRoot);
        File.WriteAllBytes(Path.Combine(store.StagesRoot, "abc.osim"), new byte[3000]);

        var warning = store.QuotaWarning(2048);

        Assert.NotNull(warning);
        Assert.Equal(3000, store.StagesSizeBytes());
        Assert.Contains("of it stage results", warning);
        Assert.Contains("Clear Cache frees the stage results", warning);
    }

    [Fact]
    public void Work_that_would_leave_less_than_the_margin_free_is_refused_with_the_figures()
    {
        Store(free: 10 * GiB).EnsureFreeSpace(5 * GiB);
        Store(free: null).EnsureFreeSpace(500 * GiB);   // free space unknown: allowed
        var e = Assert.Throws<SimulationStorageException>(() => Store(free: 3 * GiB).EnsureFreeSpace(2 * GiB));
        Assert.Contains("needs about 2.0 GB and 3.0 GB is free", e.Message);
        Assert.Contains("keeps 2.0 GB free", e.Message);
        Assert.IsAssignableFrom<InvalidOperationException>(e);   // shown to the user as it is (UserMessages)
    }

    [Fact]
    public void The_quota_warning_appears_only_above_the_quota()
    {
        var store = Store();
        Directory.CreateDirectory(store.RawDataFolder(Study));
        File.WriteAllBytes(Path.Combine(store.RawDataFolder(Study), "raw.osim"), new byte[2048]);
        Assert.Equal(2048, store.CacheSizeBytes());
        Assert.Null(store.QuotaWarning(2048));
        Assert.Contains("more than the", store.QuotaWarning(1024));
        Assert.Equal(20L * GiB, GlobalConfig.DefaultSimulationCacheQuotaBytes);
        Assert.Equal(0, new SimulationStore(Path.Combine(_root, "empty"), Path.Combine(_root, "empty", "Assets")).CacheSizeBytes());
    }

    [Fact]
    public void A_uid_with_a_path_in_it_is_refused()
    {
        var store = Store();
        Assert.Throws<ArgumentException>(() => store.RawDataFolder("../x"));
        Assert.Throws<ArgumentException>(() => store.ReconstructionFolder("a/b"));
        Assert.Throws<ArgumentException>(() => SimulationStore.StoredReconstructionPath(""));
    }

    [Fact]
    public void Deleting_study_files_removes_raw_data_staging_and_reconstructions()
    {
        var store = Store();
        Directory.CreateDirectory(store.RawDataFolder(Study));
        store.StagingRawFolder(Study);
        Directory.CreateDirectory(store.ReconstructionFolder(Recon));

        store.DeleteStudyFiles(Study, [Recon]);

        Assert.True(store.RawDataNotOnThisComputer(Study));
        Assert.False(Directory.Exists(store.ReconstructionFolder(Recon)));
        Assert.False(Directory.Exists(Path.Combine(store.StagingRoot, Study)));
        store.DeleteStudyFiles(Study, [Recon]);   // already gone: nothing to do, nothing thrown
    }
}
