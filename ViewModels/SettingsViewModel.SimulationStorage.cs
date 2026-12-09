using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.ViewModels.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Simulation, storage (step 6.10b): the simulation cache's location (read-only, Open Folder), its size (worked out off
/// the UI thread), the quota and the stage-cache cap (this computer's, saved at once to <c>simulation-settings.json</c>) and
/// Clear Cache (asks first; never touches raw data or the reconstructions under Assets).
/// </summary>
public partial class SettingsViewModel
{
    private bool _loadingSimulationStorage;

    /// <summary>Settings' own dialogs (Clear Cache asks first).</summary>
    public DialogManager SimulationDialog { get; } = new();

    /// <summary>The simulation cache folder (beside Assets; never backed up).</summary>
    public string SimulationCacheFolder => SimulationStore.Default.CacheRoot;

    /// <summary>"3.2 GB, of which stage results 1.1 GB".</summary>
    [ObservableProperty] private string _simulationCacheSizeText = "Working out the size…";

    /// <summary>The quota above which the Studies tab warns, GB (binary).</summary>
    [ObservableProperty] private decimal? _simulationQuotaGb;

    /// <summary>The stage cache's cap, GB (binary): above it the least recently used stage results are deleted.</summary>
    [ObservableProperty] private decimal? _simulationStageCapGb;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearSimulationCacheCommand))]
    private bool _isClearingSimulationCache;

    /// <summary>The smallest and largest quota or cap, GB.</summary>
    public decimal SimulationLimitMinimumGb => SimulationStorageSettings.MinimumBytes / SimulationStorageSettings.BytesPerGiB;

    public decimal SimulationLimitMaximumGb => SimulationStorageSettings.MaximumBytes / SimulationStorageSettings.BytesPerGiB;

    /// <summary>The size refresh the page started (tests await it).</summary>
    internal Task SimulationStorageTask { get; private set; } = Task.CompletedTask;

    private void LoadSimulationStorage()
    {
        _loadingSimulationStorage = true;
        var current = SimulationStorageSettings.Current;
        SimulationQuotaGb = Gb(current.CacheQuotaBytes);
        SimulationStageCapGb = Gb(current.StageCacheCapBytes);
        _loadingSimulationStorage = false;
        SimulationStorageTask = RefreshSimulationStorageAsync();
    }

    private static decimal Gb(long bytes) => Math.Round((decimal)bytes / SimulationStorageSettings.BytesPerGiB, 1);

    /// <summary>Works out the cache's size on the thread pool (a folder walk), then shows it.</summary>
    public async Task RefreshSimulationStorageAsync()
    {
        // The last result (from this visit or an earlier one) shows with its age while the cache is measured again (SET-06).
        if (_lastCacheMeasure is { } last) SimulationCacheSizeText = WithAge(last.Text, last.At);
        IsMeasuringCache = true;
        try
        {
            var store = SimulationStore.Default;
            var (total, stages) = await Task.Run(() => CacheSizes(store));
            var text = total < 0
                ? "The size could not be worked out."
                : $"{SimulationSizes.Size(total)}, of which stage results {SimulationSizes.Size(stages)}";
            var at = DateTime.Now;
            if (total >= 0) _lastCacheMeasure = (text, at);
            SimulationCacheSizeText = total < 0 ? text : WithAge(text, at);
        }
        finally
        {
            IsMeasuringCache = false;
        }
    }

    /// <summary>The cache's last measured size and when, kept between visits so the page shows it at once.</summary>
    private static (string Text, DateTime At)? _lastCacheMeasure;

    /// <summary>The cache is being measured: a skeleton when there is no earlier result, else "Measuring again…".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCacheSkeleton))]
    [NotifyCanExecuteChangedFor(nameof(MeasureCacheAgainCommand))]
    private bool _isMeasuringCache;

    public bool ShowsCacheSkeleton => IsMeasuringCache && _lastCacheMeasure is null;

    /// <summary>"4.2 GB, of which stage results 3.1 GB · measured 3 min ago".</summary>
    internal static string WithAge(string text, DateTime at)
    {
        var minutes = (int)Math.Floor((DateTime.Now - at).TotalMinutes);
        var age = minutes < 1 ? "measured just now"
            : minutes < 60 ? string.Create(CultureInfo.CurrentCulture, $"measured {minutes} min ago")
            : "measured at " + at.ToString("HH:mm", CultureInfo.CurrentCulture);
        return $"{text} · {age}";
    }

    private bool CanMeasureCacheAgain() => !IsMeasuringCache;

    /// <summary>Measure Again: works the cache's size out again.</summary>
    [RelayCommand(CanExecute = nameof(CanMeasureCacheAgain))]
    private void MeasureCacheAgain() => SimulationStorageTask = RefreshSimulationStorageAsync();

    private static (long Total, long Stages) CacheSizes(SimulationStore store)
    {
        try
        {
            return (store.CacheSizeBytes(), store.StagesSizeBytes());
        }
        catch (IOException e)
        {
            LogService.Warn("Could not work out the size of the simulation cache", e);
        }
        catch (UnauthorizedAccessException e)
        {
            LogService.Warn("Could not work out the size of the simulation cache", e);
        }
        return (-1L, 0L);
    }

    partial void OnSimulationQuotaGbChanged(decimal? value) => SaveSimulationStorage();

    partial void OnSimulationStageCapGbChanged(decimal? value) => SaveSimulationStorage();

    private void SaveSimulationStorage()
    {
        if (_loadingSimulationStorage || SimulationQuotaGb is not { } quota || SimulationStageCapGb is not { } cap) return;
        var settings = new SimulationStorageSettings((long)(quota * SimulationStorageSettings.BytesPerGiB), (long)(cap * SimulationStorageSettings.BytesPerGiB));
        if (!SimulationStorageSettings.Save(settings))
            NotifyUser("Settings", "The simulation cache settings could not be saved.", success: false);
    }

    /// <summary>Opens the simulation cache folder in the file manager.</summary>
    [RelayCommand]
    private async Task OpenSimulationCacheFolder(Control? anchor)
    {
        Directory.CreateDirectory(SimulationCacheFolder);
        if (!await LauncherService.OpenFolderAsync(anchor, SimulationCacheFolder))
            NotifyUser("Settings", "The simulation cache folder could not be opened.", success: false);
    }

    private bool CanClearSimulationCache() => !IsClearingSimulationCache;

    /// <summary>Clear Cache: asks first, then deletes the stage results, thumbnails and stage previews (made again when needed).</summary>
    [RelayCommand(CanExecute = nameof(CanClearSimulationCache))]
    private void ClearSimulationCache()
    {
        SimulationDialog.CreateDialog("Clear the simulation cache?",
                "Stage results, thumbnails and stage previews are deleted; Olympus makes them again when it needs them, so the next " +
                "acquisition of a changed study may take longer. Raw data and the reconstructions in Assets are kept.")
            .WithPrimaryButton("Clear Cache", () =>
            {
                SimulationDialog.Close(true);
                SimulationStorageTask = ClearSimulationCacheNowAsync();
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => SimulationDialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Clears the cache on the thread pool and shows the new size.</summary>
    internal async Task ClearSimulationCacheNowAsync()
    {
        IsClearingSimulationCache = true;
        try
        {
            long freed = 0;
            var store = SimulationStore.Default;
            if (await TryAsync("Settings", async () => freed = await Task.Run(store.ClearCache), failure: "Could not clear the simulation cache."))
                NotifyUser("Settings", string.Create(CultureInfo.CurrentCulture, $"Simulation cache cleared: {SimulationSizes.Size(Math.Max(0, freed))} freed."));
            await RefreshSimulationStorageAsync();
        }
        finally
        {
            IsClearingSimulationCache = false;
        }
    }
}
