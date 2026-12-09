using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>Step 6.10b: Delete Raw Data…, the Studies footer worked out off the UI thread, Clear Cache and the cache settings.</summary>
public class SimulationStorageTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static void As(Action action)
    {
        GlobalConfig.currentUser = Pat;
        try { action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    private static string WriteRawData(string studyUid)
    {
        var folder = Directory.CreateDirectory(SimulationStore.Default.RawDataFolder(studyUid)).FullName;
        File.WriteAllBytes(Path.Combine(folder, SimulationJobs.RawDataFileName), new byte[1024]);
        return folder;
    }

    [AvaloniaFact]
    public void Delete_Raw_Data_keeps_the_reconstructions_and_the_study_shows_raw_data_not_on_this_computer()
    {
        using var db = TestDatabase.Create();
        var (id, reconstructions) = StudyActionsTests.CompleteWithFiles(files: 2);
        var study = SimulationManager.Get(id)!;
        var raw = WriteRawData(study.Uid);
        try
        {
            using var tab = new StudiesTabViewModel(_ => { }, () => { });
            tab.Select(id);
            Assert.True(tab.SelectedStudy!.CanDeleteRawData);
            Assert.False(tab.SelectedStudy.RawDataNotOnThisComputer);
            Assert.True(tab.DeleteRawDataCommand.CanExecute(null));

            As(() => tab.DeleteRawDataCommand.Execute(null));

            Assert.False(Directory.Exists(raw));
            Assert.Equal(2, Directory.GetFiles(reconstructions).Length);
            Assert.Equal(0, SimulationManager.Get(id)!.RawBytes);
            Assert.Equal(SimulatedStudyState.Complete, SimulationManager.Get(id)!.State);
            Assert.True(tab.SelectedStudy!.RawDataNotOnThisComputer);
            Assert.Contains(tab.SelectedStudy.Facts, f => f.Value == StudyRow.RawDataNotOnThisComputerText);
            Assert.False(tab.DeleteRawDataCommand.CanExecute(null));
            Assert.Single(Db.Query("SELECT ID FROM AuditLog WHERE Entity = $e AND Field = 'RawData'", r => r.GetInt64(0), ("$e", SimulationManager.Entity)));
        }
        finally
        {
            StudyActionsTests.TryDelete(raw);
            StudyActionsTests.TryDelete(reconstructions);
        }
    }

    [AvaloniaFact]
    public void Delete_Raw_Data_is_refused_while_Running()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Running);
        GlobalConfig.currentUser = Pat;
        try
        {
            var e = Assert.Throws<InvalidOperationException>(() => SimulationManager.DeleteRawData(id));
            Assert.Equal("Cancel the simulation first.", e.Message);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public async Task The_footer_is_worked_out_off_the_UI_thread_and_warns_over_the_quota()
    {
        using var db = TestDatabase.Create();
        SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        var quota = GlobalConfig.simulationCacheQuotaBytes;
        var stages = Directory.CreateDirectory(SimulationStore.Default.StagesRoot).FullName;
        var file = Path.Combine(stages, "test-footer.bin");
        File.WriteAllBytes(file, new byte[4096]);
        GlobalConfig.simulationCacheQuotaBytes = 1;
        try
        {
            using var tab = new StudiesTabViewModel(_ => { }, () => { });
            Assert.Equal("1 study · working out the size…", tab.StorageText);
            await tab.SizesTask;
            Assert.StartsWith("1 study · ", tab.StorageText);
            Assert.EndsWith("(not backed up)", tab.StorageText);
            Assert.True(tab.HasQuotaWarning);
        }
        finally
        {
            GlobalConfig.simulationCacheQuotaBytes = quota;
            File.Delete(file);
        }
    }

    [AvaloniaFact]
    public void Clear_Cache_deletes_stage_results_thumbnails_and_previews_but_never_raw_data_or_reconstructions()
    {
        var store = SimulationStore.Default;
        var uid = Guid.NewGuid().ToString("N");
        var stage = Path.Combine(Directory.CreateDirectory(store.StagesRoot).FullName, "clear-test.bin");
        var thumb = Path.Combine(Directory.CreateDirectory(store.ThumbnailsRoot).FullName, "clear-test.png");
        var preview = Path.Combine(Directory.CreateDirectory(store.PreviewsFolder(uid)).FullName, "rasterise.png");
        var raw = WriteRawData(uid);
        var reconstruction = Directory.CreateDirectory(store.ReconstructionFolder(uid)).FullName;
        File.WriteAllBytes(Path.Combine(reconstruction, "0001.dcm"), [1, 2, 3]);
        foreach (var f in new[] { stage, thumb, preview }) File.WriteAllBytes(f, new byte[2048]);
        try
        {
            var freed = store.ClearCache();

            Assert.True(freed >= 3 * 2048);
            Assert.False(File.Exists(stage));
            Assert.False(File.Exists(thumb));
            Assert.False(File.Exists(preview));
            Assert.True(File.Exists(Path.Combine(raw, SimulationJobs.RawDataFileName)));
            Assert.True(File.Exists(Path.Combine(reconstruction, "0001.dcm")));
        }
        finally
        {
            StudyActionsTests.TryDelete(raw);
            StudyActionsTests.TryDelete(reconstruction);
        }
    }

    [AvaloniaFact]
    public async Task Settings_Simulation_shows_the_cache_and_saves_the_quota_and_cap()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().First(u => u.Username == "Admin");
        var before = SimulationStorageSettings.Current;
        var path = Path.Combine(GlobalConfig.appFolder, SimulationStorageSettings.FileName);
        try
        {
            var settings = new Olympus_2.ViewModels.SettingsViewModel();
            settings.ShowSection(Olympus_2.ViewModels.SettingsViewModel.SimulationSection);
            await settings.SimulationStorageTask;
            Assert.Equal(SimulationStore.Default.CacheRoot, settings.SimulationCacheFolder);
            Assert.Contains("of which stage results", settings.SimulationCacheSizeText);
            Assert.Equal(20m, settings.SimulationQuotaGb);

            settings.SimulationQuotaGb = 40m;
            Assert.Equal(40L * SimulationStorageSettings.BytesPerGiB, GlobalConfig.simulationCacheQuotaBytes);
            Assert.Equal(40L * SimulationStorageSettings.BytesPerGiB, SimulationStorageSettings.Load(GlobalConfig.appFolder).CacheQuotaBytes);

            await settings.ClearSimulationCacheNowAsync();
            Assert.False(settings.IsClearingSimulationCache);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            if (File.Exists(path)) File.Delete(path);
            GlobalConfig.simulationCacheQuotaBytes = before.CacheQuotaBytes;
            GlobalConfig.simulationStageCacheCapBytes = before.StageCacheCapBytes;
        }
    }

    [Fact]
    public void The_cache_settings_are_saved_for_this_computer_read_back_and_kept_within_their_limits()
    {
        var before = SimulationStorageSettings.Current;
        var path = Path.Combine(GlobalConfig.appFolder, SimulationStorageSettings.FileName);
        try
        {
            Assert.True(SimulationStorageSettings.Save(new SimulationStorageSettings(30 * SimulationStorageSettings.BytesPerGiB, 1)));
            Assert.Equal(30 * SimulationStorageSettings.BytesPerGiB, GlobalConfig.simulationCacheQuotaBytes);
            Assert.Equal(SimulationStorageSettings.MinimumBytes, GlobalConfig.simulationStageCacheCapBytes);   // clamped up to 1 GB
            Assert.Equal(SimulationStorageSettings.Current, SimulationStorageSettings.Load(GlobalConfig.appFolder));

            File.WriteAllText(path, "not json");
            Assert.Equal(SimulationStorageSettings.Default, SimulationStorageSettings.Load(GlobalConfig.appFolder));
        }
        finally
        {
            File.Delete(path);
            GlobalConfig.simulationCacheQuotaBytes = before.CacheQuotaBytes;
            GlobalConfig.simulationStageCacheCapBytes = before.StageCacheCapBytes;
        }
    }
}
