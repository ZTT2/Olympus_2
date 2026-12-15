using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Exports (Q17, this computer): one folder, a folder pattern and a file name pattern for every PDF, CSV and ZIP export, with a
/// live example. Off until a folder is chosen. Saved as you type (when the patterns are usable) in <c>display-settings.json</c>.
/// </summary>
public partial class SettingsViewModel
{
    public const string ExportsSection = "exports";

    public bool IsExportsShown => CurrentSection?.Key == ExportsSection;

    private bool _loadingExports;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ExportsExample), nameof(ExportsIsOn), nameof(ExportsProblem))]
    private string? _exportsFolder;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ExportsExample), nameof(ExportsProblem))]
    private string _exportsFolderPattern = ExportNaming.DefaultFolderPattern;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ExportsExample), nameof(ExportsProblem))]
    private string _exportsFilePattern = ExportNaming.DefaultFilePattern;

    public bool ExportsIsOn => !string.IsNullOrWhiteSpace(ExportsFolder);

    /// <summary>The tokens a pattern may use, for the hint under the fields.</summary>
    public string ExportsTokens => string.Join(" ", ExportNaming.TokenNames.Select(t => "{" + t + "}"));

    /// <summary>The path the patterns give for a sample export, or why they give none.</summary>
    public string ExportsExample => ExportsProblem ?? ExportNaming.Example(ExportsFolder, ExportsFolderPattern, ExportsFilePattern, DateTime.Today);

    /// <summary>Why the patterns can't be used, or null.</summary>
    public string? ExportsProblem
    {
        get
        {
            var unknown = ExportNaming.UnknownTokens(ExportsFolderPattern).Concat(ExportNaming.UnknownTokens(ExportsFilePattern)).FirstOrDefault();
            if (unknown is not null) return $"{{{unknown}}} is not a token. Use {ExportsTokens}.";
            if (string.IsNullOrWhiteSpace(ExportsFilePattern)) return "Type a file name pattern, for example " + ExportNaming.DefaultFilePattern + ".";
            return null;
        }
    }

    private void LoadExports()
    {
        _loadingExports = true;
        var o = UiScaleService.Settings.Exports ?? new ExportOptions();
        ExportsFolder = o.BaseFolder;
        ExportsFolderPattern = o.FolderPattern;
        ExportsFilePattern = o.FilePattern;
        _loadingExports = false;
    }

    partial void OnExportsFolderChanged(string? value) => SaveExports();
    partial void OnExportsFolderPatternChanged(string value) => SaveExports();
    partial void OnExportsFilePatternChanged(string value) => SaveExports();

    private void SaveExports()
    {
        if (_loadingExports || ExportsProblem is not null) return;
        UiScaleService.Settings.Exports = new ExportOptions
        {
            BaseFolder = string.IsNullOrWhiteSpace(ExportsFolder) ? null : ExportsFolder.Trim(),
            FolderPattern = ExportsFolderPattern ?? "",
            FilePattern = ExportsFilePattern
        };
        UiScaleService.Save();
    }

    /// <summary>Browse: chooses the base folder.</summary>
    [RelayCommand]
    private async Task BrowseExportsFolder(Control? anchor)
    {
        if (anchor is null || TopLevel.GetTopLevel(anchor) is not { } top) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder for exports" });
        if (folders.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault() is { } path) ExportsFolder = path;
    }

    /// <summary>Turn off: back to Save As every time (the patterns stay).</summary>
    [RelayCommand]
    private void TurnExportsOff() => ExportsFolder = null;
}
