using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Admin › Backups › Asset backup: folder, *Back up assets now*, run after automatic backups, last run, storage used.
/// It holds no reference to the page: its toasts go through <c>notify</c> and its reads report on the page's load banner.
/// </summary>
public sealed partial class AssetBackupViewModel : ViewModelBase
{
    private readonly Action<string, string, bool> _notify;
    private readonly LoadState _pageLoading;

    /// <param name="notify">Shows a toast on the page (title, message, success).</param>
    /// <param name="pageLoading">The page's load state: a failed storage read shows on the page's banner, with Retry.</param>
    public AssetBackupViewModel(Action<string, string, bool> notify, LoadState pageLoading)
    {
        _notify = notify;
        _pageLoading = pageLoading;
    }

    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    private bool _loadingAssetBackup;
    private string? _lastAssetProblem;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackUpAssetsNowCommand))]
    [NotifyPropertyChangedFor(nameof(HasAssetBackupFolder), nameof(AssetBackupFolderText))]
    private string? _assetBackupFolder = BackupService.Settings.AssetBackupFolder;

    [ObservableProperty] private bool _assetBackupAfterAutomatic = BackupService.Settings.AssetBackupAfterAutomatic;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackUpAssetsNowCommand))]
    private bool _isAssetBackupRunning;

    /// <summary>0–100 while an asset backup runs.</summary>
    [ObservableProperty] private double _assetBackupProgress;

    [ObservableProperty] private string _assetBackupProgressText = string.Empty;

    /// <summary>"Image series 12.4 MB · Simulation 2.1 MB (cache 3.0 GB, not backed up) · asset folder 1.3 GB".</summary>
    [ObservableProperty] private string _assetStorageText = "Working out the storage used…";

    public bool HasAssetBackupFolder => !string.IsNullOrWhiteSpace(AssetBackupFolder);

    public string AssetBackupFolderText => HasAssetBackupFolder ? AssetBackupFolder! : "No folder chosen";

    public string AssetBackupSummary
    {
        get
        {
            var last = BackupService.Settings.LastAssetBackup is { } at
                ? "Last asset backup " + at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
                : "No asset backup yet.";
            return _lastAssetProblem is null ? last : $"{last} The last run didn't complete: {_lastAssetProblem}";
        }
    }

    partial void OnAssetBackupFolderChanged(string? value) => SaveAssetBackupSettings();

    partial void OnAssetBackupAfterAutomaticChanged(bool value) => SaveAssetBackupSettings();

    private void SaveAssetBackupSettings()
    {
        if (_loadingAssetBackup) return;
        var settings = BackupService.Settings;
        settings.AssetBackupFolder = AssetBackupFolder.NullIfBlank();
        settings.AssetBackupAfterAutomatic = AssetBackupAfterAutomatic;
        if (!BackupService.SaveSettings())
            NotifyUser("Backups", "The backup settings could not be saved.", success: false);
    }

    /// <summary>Called with the other backup settings when the page loads.</summary>
    internal void Load()
    {
        _loadingAssetBackup = true;
        try
        {
            AssetBackupFolder = BackupService.Settings.AssetBackupFolder;
            AssetBackupAfterAutomatic = BackupService.Settings.AssetBackupAfterAutomatic;
        }
        finally
        {
            _loadingAssetBackup = false;
        }
        OnPropertyChanged(nameof(AssetBackupSummary));
        AssetStorageRefresh = RefreshAssetStorageAsync();
    }

    /// <summary>The storage refresh the page started on its own (tests wait on it instead of a delay).</summary>
    internal Task AssetStorageRefresh { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Works out the storage used by image series, the simulation (its reconstructions under Assets, which the asset backup copies,
    /// and its cache beside Assets, which it never copies) and the whole asset folder (folder walks off the UI thread).
    /// </summary>
    public async Task RefreshAssetStorageAsync()
    {
        var store = Services.Simulation.SimulationStore.Default;
        var (assets, reconstructions, cache) = await Task.Run(() =>
            (FolderSize(GlobalConfig.assetsRoot), FolderSize(store.StudiesRoot), FolderSize(store.CacheRoot)));
        await _pageLoading.Run("the image storage used", () => ImageSeriesManager.TotalSizeBytes(),
            images => AssetStorageText = $"Image series {ImageSeries.FormatSize(images)} · Simulation {ImageSeries.FormatSize(reconstructions)} " +
                                         $"(cache {ImageSeries.FormatSize(cache)}, not backed up) · asset folder {ImageSeries.FormatSize(assets)}");
    }

    private static long FolderSize(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length)
                : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    [RelayCommand]
    private async Task ChooseAssetBackupFolder(Control? anchor)
    {
        if (anchor is null || TopLevel.GetTopLevel(anchor) is not { } top) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the asset backup folder" });
        if (folders.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault() is { } path) AssetBackupFolder = path;
    }

    private bool CanBackUpAssets => HasAssetBackupFolder && !IsAssetBackupRunning;

    /// <summary>*Back up assets now*: copies new and changed asset files to the chosen folder, with progress.</summary>
    [RelayCommand(CanExecute = nameof(CanBackUpAssets))]
    private async Task BackUpAssetsNow()
    {
        if (AssetBackupFolder is not { } folder) return;
        IsAssetBackupRunning = true;
        AssetBackupProgress = 0;
        AssetBackupProgressText = "Looking for new and changed files…";
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            AssetBackupProgress = p.Total == 0 ? 100 : 100.0 * p.Done / p.Total;
            AssetBackupProgressText = $"{p.Done.ToString(CultureInfo.CurrentCulture)} of {p.Total.ToString(CultureInfo.CurrentCulture)} files checked";
        });
        try
        {
            var problem = await AttemptAsync(async () =>
            {
                var result = await AssetBackupService.RunAsync(folder, progress, CancellationToken.None);
                _lastAssetProblem = result.Completed ? null : result.Errors.FirstOrDefault();
                NotifyUser("Backups", result.Completed
                    ? $"Assets backed up: {AssetBackupService.Summary(result)}."
                    : $"The asset backup didn't complete: {result.Errors.FirstOrDefault()}", success: result.Completed);
            }, "The asset backup failed.");
            if (problem is not null)
            {
                _lastAssetProblem = problem;
                NotifyUser("Backups", problem, success: false);
            }
        }
        finally
        {
            IsAssetBackupRunning = false;
            AssetBackupProgressText = string.Empty;
            OnPropertyChanged(nameof(AssetBackupSummary));
        }
    }
}
