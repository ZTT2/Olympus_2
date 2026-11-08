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
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Admin › Backups › Asset backup: folder, *Back up assets now*, run after automatic backups, last run, storage used.
public partial class AdminViewModel
{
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

    /// <summary>"Image series 12.4 MB · asset folder 1.3 GB".</summary>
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
        settings.AssetBackupFolder = string.IsNullOrWhiteSpace(AssetBackupFolder) ? null : AssetBackupFolder.Trim();
        settings.AssetBackupAfterAutomatic = AssetBackupAfterAutomatic;
        if (!BackupService.SaveSettings())
            Notify("Backups", "The backup settings could not be saved.", success: false);
    }

    /// <summary>Called with the other backup settings when the page loads.</summary>
    private void LoadAssetBackup()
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
        _ = RefreshAssetStorageAsync();
    }

    /// <summary>Works out the storage used by image series and the whole asset folder (folder walk off the UI thread).</summary>
    public async Task RefreshAssetStorageAsync()
    {
        long images;
        try
        {
            images = ImageSeriesManager.TotalSizeBytes();
        }
        catch (SqliteException)
        {
            images = 0;
        }
        var assets = await Task.Run(() => FolderSize(GlobalConfig.assetsRoot));
        AssetStorageText = $"Image series {ImageSeries.FormatSize(images)} · asset folder {ImageSeries.FormatSize(assets)}";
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
            var result = await AssetBackupService.RunAsync(folder, progress, CancellationToken.None);
            _lastAssetProblem = result.Completed ? null : result.Errors.FirstOrDefault();
            Notify("Backups", result.Completed
                ? $"Assets backed up: {AssetBackupService.Summary(result)}."
                : $"The asset backup didn't complete: {result.Errors.FirstOrDefault()}", success: result.Completed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _lastAssetProblem = e.Message;
            Notify("Backups", $"The asset backup failed: {e.Message}", success: false);
        }
        finally
        {
            IsAssetBackupRunning = false;
            AssetBackupProgressText = string.Empty;
            OnPropertyChanged(nameof(AssetBackupSummary));
        }
    }
}
