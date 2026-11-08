using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One image series in a unit's Images tab.</summary>
public sealed class ImageSeriesRow
{
    public ImageSeriesRow(ImageSeries series, string groupTitle, bool isFirstInGroup, string sessionText)
    {
        Series = series;
        GroupTitle = groupTitle;
        IsFirstInGroup = isFirstInGroup;
        SessionText = sessionText;
    }

    public ImageSeries Series { get; }
    public string GroupTitle { get; }
    public bool IsFirstInGroup { get; }

    /// <summary>The linked test session ("Annual survey 2026-11-07 (signed)"), or empty.</summary>
    public string SessionText { get; }

    public string Title => Series.Kind == SeriesKinds.Artifact
        ? Series.Description ?? Series.ScanSetting
        : string.IsNullOrWhiteSpace(Series.SeriesDescription) ? Series.ScanSetting : Series.SeriesDescription!;

    public string DateText => (Series.AcquisitionDate ?? Series.CreatedAt).ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);
    public string KindText => Series.KindText;
    public string ImagesText => $"{Series.ImageCount} image{(Series.ImageCount == 1 ? "" : "s")}";
    public string SizeText => Series.SizeText;
    public bool IsBaseline => Series.IsBaseline;

    public string BaselineText => Series.IsBaseline ? "Baseline"
        : Series.BaselineUntil is { } until ? "Baseline until " + until.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)
        : string.Empty;

    public Avalonia.Media.FontWeight BaselineWeight => Series.IsBaseline ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal;

    public bool FilesMissing => Series.FilesMissing;
}

/// <summary>Image series with the same scan setting (artifact records form the last group).</summary>
public sealed record ImageSeriesGroup(string Title, IReadOnlyList<ImageSeriesRow> Items);

/// <summary>
/// The unit's Images tab (Equipment Manager; read-only in the Client Report Viewer): saved image series grouped by scan
/// setting, artifact records last, with baselines, opening in the viewer window, details, deletion and ZIP download.
/// </summary>
public sealed partial class UnitImagesViewModel : ViewModelBase
{
    public const string ArtifactGroupTitle = "Artifact records";

    private readonly DialogManager _dialog;
    private readonly Action<string, string, bool> _notify;
    private Units? _unit;

    public UnitImagesViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
    {
        _dialog = dialog;
        _notify = notify;
        IsReadOnly = readOnly;
        if (!readOnly)
        {
            dialog.Register<ImageSeriesDetailsView, ImageSeriesDetailsViewModel>();
            dialog.Register<SaveSeriesView, SaveSeriesViewModel>();
        }
    }

    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;

    [ObservableProperty] private IReadOnlyList<ImageSeriesGroup> _groups = Array.Empty<ImageSeriesGroup>();

    /// <summary>Every row in display order (groups flattened, each group's first row carries its title).</summary>
    public ObservableCollection<ImageSeriesRow> Rows { get; } = new();

    public ObservableCollection<ImageSeriesRow> BaselineHistory { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(CanEditSelected), nameof(SelectedIsTestSeries), nameof(HasBaselineHistory))]
    private ImageSeriesRow? _selected;

    [ObservableProperty] private string _storageText = string.Empty;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEmpty))] private bool _hasSeries;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEmpty))] private bool _unitSelected;
    [ObservableProperty] private bool _isBusy;

    public bool HasSelected => Selected is not null;
    public bool CanEditSelected => CanEdit && Selected is not null;
    public bool SelectedIsTestSeries => Selected?.Series.Kind == SeriesKinds.Test;
    public bool HasBaselineHistory => BaselineHistory.Count > 0;
    public bool ShowEmpty => UnitSelected && !HasSeries;

    public string EmptyText => CanEdit
        ? "No image series yet. Use Add image series… here, or Save to unit… in the DICOM Viewer."
        : "No images have been shared for this unit yet.";

    public void Load(Units? unit, Sites? site)
    {
        _unit = unit;
        Reload(null);
    }

    /// <summary>Reloads the list, keeping the selection.</summary>
    public void Refresh() => Reload(Selected?.Series.Id);

    private void Reload(int? selectId)
    {
        Rows.Clear();
        UnitSelected = _unit?.id is not null;
        if (_unit?.id is not { } unitId)
        {
            Groups = Array.Empty<ImageSeriesGroup>();
            HasSeries = false;
            StorageText = string.Empty;
            Selected = null;
            return;
        }

        List<ImageSeries> all;
        Dictionary<int, TestSession> sessions;
        try
        {
            all = ImageSeriesManager.ForUnit(unitId);
            sessions = TestManager.GetSessions(unitId).Where(s => s.Id is not null).ToDictionary(s => s.Id!.Value);
        }
        catch (SqliteException e)
        {
            LogService.Warn("[Olympus] Could not read the unit's image series.", e);
            all = new List<ImageSeries>();
            sessions = new Dictionary<int, TestSession>();
        }

        string SessionText(ImageSeries s) =>
            s.TestSessionId is { } id && sessions.TryGetValue(id, out var session)
                ? $"{session.TestType} {session.TestDateDisplay}{(session.IsSigned ? " (signed)" : session.Status == TestSession.Draft ? " (draft)" : "")}"
                : string.Empty;

        var groups = new List<ImageSeriesGroup>();
        void AddGroup(string title, IEnumerable<ImageSeries> items)
        {
            var rows = items.Select((s, i) => new ImageSeriesRow(s, title, i == 0, SessionText(s))).ToList();
            if (rows.Count == 0) return;
            groups.Add(new ImageSeriesGroup(title, rows));
            foreach (var r in rows) Rows.Add(r);
        }
        foreach (var g in all.Where(s => s.Kind != SeriesKinds.Artifact).GroupBy(s => s.ScanSetting)
                     .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            AddGroup(g.Key, g);
        AddGroup(ArtifactGroupTitle, all.Where(s => s.Kind == SeriesKinds.Artifact));

        Groups = groups;
        HasSeries = all.Count > 0;
        StorageText = all.Count == 0 ? "No images saved for this unit yet."
            : $"This unit's images use {ImageSeries.FormatSize(all.Sum(s => s.SizeBytes))}";
        Selected = Rows.FirstOrDefault(r => r.Series.Id == selectId);
        RefreshBaselineHistory();
    }

    partial void OnSelectedChanged(ImageSeriesRow? value) => RefreshBaselineHistory();

    private void RefreshBaselineHistory()
    {
        BaselineHistory.Clear();
        if (Selected?.Series is { Kind: SeriesKinds.Test } s)
            foreach (var b in ImageSeriesManager.BaselineHistory(s.UnitId, s.ScanSetting))
                BaselineHistory.Add(new ImageSeriesRow(b, s.ScanSetting, false, string.Empty));
        OnPropertyChanged(nameof(HasBaselineHistory));
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private Task Open() => Selected is { } r ? DicomViewerWindow.OpenAsync(r.Series) : Task.CompletedTask;

    [RelayCommand]
    private async Task CompareWithBaseline()
    {
        if (Selected?.Series is not { Kind: SeriesKinds.Test } s)
        {
            _notify("Images", "Choose a test series to compare with its baseline.", false);
            return;
        }
        var baseline = ImageSeriesManager.BaselineFor(s.UnitId, s.ScanSetting);
        if (baseline is null) _notify("Images", $"No baseline for {s.ScanSetting} yet.", false);
        else if (baseline.Id == s.Id) _notify("Images", $"This series is the baseline for {s.ScanSetting}.", false);
        else await DicomViewerWindow.OpenAsync(s, compareWithBaseline: true);
    }

    [RelayCommand]
    private void MarkAsBaseline()
    {
        if (IsReadOnly || Selected is not { } row) return;
        if (row.Series.Kind != SeriesKinds.Test)
        {
            _notify("Images", "Only test series can be baselines.", false);
            return;
        }
        try
        {
            ImageSeriesManager.SetBaseline(row.Series.Id, DateTime.UtcNow);
            _notify("Images", $"Baseline for {row.Series.ScanSetting} set.", true);
            Reload(row.Series.Id);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            _notify("Images", e.Message, false);
        }
    }

    [RelayCommand]
    private void EditDetails()
    {
        if (IsReadOnly || Selected is not { } row) return;
        var editor = new ImageSeriesDetailsViewModel(_dialog, row.Series);
        _dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                _notify("Images", "Details saved.", true);
                Reload(row.Series.Id);
            })
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private void Delete()
    {
        if (IsReadOnly || Selected is not { } row) return;
        _dialog.CreateDialog($"Delete this {row.KindText.ToLowerInvariant()}?",
                $"{row.Series.ScanSetting} · {row.DateText} · {row.ImagesText}. Its files are removed from this computer.")
            .WithPrimaryButton("Delete", () =>
                {
                    _dialog.Close(true);
                    DeleteSeries(row);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Deletes a series (after the confirmation); a series linked to a signed test is refused with a message.</summary>
    public bool DeleteSeries(ImageSeriesRow row)
    {
        try
        {
            ImageSeriesManager.Delete(row.Series.Id);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            _notify("Images", e.Message, false);
            return false;
        }
        _notify("Images", "Image series deleted.", true);
        Reload(null);
        return true;
    }

    [RelayCommand]
    private async Task DownloadZip()
    {
        if (Selected is not { } row || ImageSeriesPicker.MainTopLevel() is not { } top) return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Download DICOM (ZIP)",
            SuggestedFileName = SeriesZipExporter.SuggestedName(row.Series),
            DefaultExtension = "zip",
            FileTypeChoices = new[] { new FilePickerFileType("ZIP archive") { Patterns = new[] { "*.zip" } } },
            ShowOverwritePrompt = true,
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        var partial = path + ".partial";
        IsBusy = true;
        try
        {
            await using (var stream = File.Create(partial))
                await SeriesZipExporter.ExportAsync(row.Series, stream, null, CancellationToken.None);
            File.Move(partial, path, overwrite: true);
            if (IsReadOnly && GlobalConfig.currentUser is { } user)
                LogService.Info($"[Olympus] Client {user.Username} downloaded series {row.Series.Uid}");
            _notify("Images", "Saved " + Path.GetFileName(path), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            try { if (File.Exists(partial)) File.Delete(partial); } catch (IOException) { }
            _notify("Images", "Could not save the ZIP: " + e.Message, false);
            LogService.Warn("[Olympus] Image series ZIP export failed.", e);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>*Add image series…*: <paramref name="source"/> "folder" picks a folder, anything else DICOM files or a ZIP.</summary>
    [RelayCommand]
    private Task AddImageSeries(string? source)
    {
        if (IsReadOnly || _unit?.id is not { } unitId) return Task.CompletedTask;
        return ImageSeriesPicker.AddAsync(_dialog, new SaveSeriesContext(unitId, null, null), source == "folder",
            ids => Reload(ids.FirstOrDefault()), _notify);
    }
}
