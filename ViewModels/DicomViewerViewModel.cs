using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>An imported series in the viewer's list (not saved anywhere).</summary>
public sealed partial class ImportedSeriesItem : ObservableObject
{
    public ImportedSeriesItem(ImportedSeries series)
    {
        Series = series;
        Title = $"{series.Modality} · {series.Description}";
        var date = series.StudyDate is { } d ? d.ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture) : "no date";
        Detail = $"{series.FrameCount.Plural("image")} · {date}";
        Group = string.Join(" · ", new[] { series.PatientName, series.StudyDescription }.Where(s => !string.IsNullOrWhiteSpace(s)));
        WarningText = string.Join(" ", series.Warnings);
    }

    public ImportedSeries Series { get; }
    public string Title { get; }
    public string Detail { get; }
    public string Group { get; }
    public string WarningText { get; }
    public bool HasWarnings => WarningText.Length > 0;

    /// <summary>The series row's tooltip: the warning text, if any, then how to open the series.</summary>
    public string Tip => HasWarnings ? $"{WarningText}\nEnter or double-click opens it; drag it onto a pane" : "Enter or double-click opens it; drag it onto a pane";

    [ObservableProperty] private Bitmap? _thumbnail;

    /// <summary>The downsampled middle frame the thumbnail is drawn from, kept so a LUT change redraws it without reading the file again.</summary>
    internal ImageFrame? ThumbnailFrame { get; set; }

    /// <summary>The window the thumbnail is drawn with (the default window of <see cref="ThumbnailFrame"/>).</summary>
    internal WindowLevel ThumbnailWindow { get; set; }

    /// <summary>True from the import until this series' thumbnail has been drawn (or could not be): its row shows a skeleton tile (DCM-05).</summary>
    [ObservableProperty] private bool _isThumbnailPending;

    /// <summary>True while the series picker lists this series' slice rows under it.</summary>
    [ObservableProperty] private bool _isExpanded;
}

/// <summary>
/// DICOM Viewer page: import series from files, folders or ZIPs, show them in 1, 2 or 4 panes, and measure on
/// them. Nothing is saved: imported files stay where they are, and ZIPs are extracted to a temporary folder
/// that is deleted when the page closes.
/// </summary>
public sealed partial class DicomViewerViewModel : PageViewModel, IDisposable
{
    public const int ThumbnailSize = 64;

    private CancellationTokenSource? _importCts;
    private readonly List<string> _tempFolders = new();

    public DicomViewerViewModel()
    {
        PageName = ApplicationPageNames.DicomViewer;
        HeaderRows.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoHeaderRows));
        Series.CollectionChanged += OnSeriesCollectionChanged;
        var first = new ViewerPaneViewModel { IsActive = true };
        Panes.Add(first);
        Attach(first);
        first.PropertyChanged += OnActivePaneLutChanged;
        Panes.CollectionChanged += OnPanesCollectionChanged;
        WatchPane(first);
        _activePane = first;
        _selectedToolOption = ToolOptions[0];
        Dialog.Register<SaveSeriesView, SaveSeriesViewModel>();
        Dialog.Register<KeyImageMarkupView, KeyImageMarkupViewModel>();
        SaveSheet.PropertyChanged += OnSaveSheetPropertyChanged;
        Skipped.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasSkipped));
            OnPropertyChanged(nameof(SkippedHeader));
            OnPropertyChanged(nameof(SkippedPillText));
            if (Skipped.Count == 0) IsSkippedListOpen = false;
        };
        // The first import of a session would otherwise pay for compiling the import code.
        DicomImportWarmUp.Start();
        PhantomAnalysis = new PhantomAnalysis.PhantomAnalysisViewModel { SaveSlices = SaveSlices, CanStore = () => CanSaveAnnotations && OpenedBySignedInAccount(), OtherSeries = () => Series.Select(i => i.Series) };
        PhantomAnalysis.Attach(first);
        // A viewer always opens after sign-in: read this account's custom presets afresh (also after a restore or a
        // sync). The hosted constructor chains to this one. Unsubscribed in Dispose: the event is static.
        WindowPresetManager.Reload();
        WindowPresetManager.Changed += OnCustomPresetsChanged;
        _focusedReadings.Changed += OnFocusedReadingChanged;
        InitCompare();
    }

    private void OnCustomPresetsChanged(object? sender, EventArgs e)
    {
        foreach (var pane in Panes) pane.RefreshPresets();
    }

    /// <summary>The Phantom analysis side panel tab (follows the active pane).</summary>
    public PhantomAnalysis.PhantomAnalysisViewModel PhantomAnalysis { get; }

    public DialogManager Dialog { get; } = new();

    public ObservableCollection<ImportedSeriesItem> Series { get; } = new();
    public ObservableCollection<SkippedFile> Skipped { get; } = new();
    public ObservableCollection<ViewerPaneViewModel> Panes { get; } = new();

    [ObservableProperty] private ViewerPaneViewModel _activePane;
    [ObservableProperty] private ImportedSeriesItem? _selectedSeries;
    [ObservableProperty] private bool _isImporting;
    [ObservableProperty] private int _importProgress;
    [ObservableProperty] private string? _statusText;
    [ObservableProperty] private ViewerTool _tool = ViewerTool.Pointer;

    public IReadOnlyList<string> TempFolders => _tempFolders;

    public bool HasSkipped => Skipped.Count > 0;

    public string SkippedHeader => $"{Skipped.Count.Plural("file")} skipped";

    /// <summary>Thumbnails of the last import; finished when every thumbnail has been drawn.</summary>
    public Task ThumbnailsTask { get; private set; } = Task.CompletedTask;

    /// <summary>The decoding of every imported frame ahead of viewing (completed when nothing is being preloaded).</summary>
    public Task PreloadTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// After <see cref="Dispose"/>: the removal of the extracted ZIP folders that were still in use (a preload, thumbnail or
    /// pane read holding a file open). Completed when nothing was left over.
    /// </summary>
    public Task TempCleanupTask { get; private set; } = Task.CompletedTask;

    private readonly CancellationTokenSource _preloadCts = new();

    /// <summary>The series each pane showed last, so the thumbnail of a series a pane stops showing can be redrawn.</summary>
    private readonly Dictionary<ViewerPaneViewModel, ImportedSeries?> _paneSeries = new();

    partial void OnActivePaneChanged(ViewerPaneViewModel? oldValue, ViewerPaneViewModel newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsActive = false;
            oldValue.PropertyChanged -= OnActivePaneLutChanged;
        }
        newValue.IsActive = true;
        newValue.PropertyChanged += OnActivePaneLutChanged;
        OnActivePaneSwitched();
        RefreshSavedScope();
        PhantomAnalysis.Attach(newValue);
        OnPropertyChanged(nameof(SelectedLut));
    }

    private const string ImportCancelledText = "Import cancelled.";

    /// <summary>Imports files, folders, DICOMDIRs or ZIPs. A running import is cancelled first.</summary>
    public async Task ImportPathsAsync(IReadOnlyList<string> paths)
    {
        _importCts?.Cancel();
        var cts = new CancellationTokenSource();
        _importCts = cts;
        IsImporting = true;
        SelectedSideTab = SidePanelTab.Series;
        ImportProgress = 0;
        StatusText = "Reading files…";
        try
        {
            // Files are read on several cores, so the counts can arrive out of order: never step back.
            var progress = new Progress<int>(n => { if (ReferenceEquals(_importCts, cts) && n > ImportProgress) ImportProgress = n; });
            var budget = SeriesPreloader.DefaultBudgetBytes();
            var result = await DicomSeriesLoader.ScanAsync(paths, progress, cts.Token, budget);
            if (cts.IsCancellationRequested)
            {
                // Nothing from a cancelled scan is shown, so its extracted ZIPs can go now.
                DeleteFolders(result.TempFolders);
                if (ReferenceEquals(_importCts, cts)) StatusText = ImportCancelledText;
                return;
            }
            _tempFolders.AddRange(result.TempFolders);

            // The page's own import makes real viewer entries, so simulated series are turned away (the hosted viewer opens them).
            var (series, refused) = IsHosted ? (result.Series, 0) : SimulatedSeriesGuard.Partition(result.Series);
            var added = new List<ImportedSeriesItem>();
            foreach (var s in series)
            {
                var item = new ImportedSeriesItem(s);
                var existing = Series.FirstOrDefault(x => x.Series.SeriesUid == s.SeriesUid && !string.IsNullOrEmpty(s.SeriesUid));
                if (existing is not null) Series[Series.IndexOf(existing)] = item;
                else Series.Add(item);
                added.Add(item);
            }
            foreach (var skip in result.Skipped) Skipped.Add(skip);
            if (series.Count > 0) SelectedSideTab = SidePanelTab.Series;

            var images = series.Sum(s => s.FrameCount);
            var skippedText = result.Skipped.Count == 0 ? string.Empty
                : $" {result.Skipped.Count.Plural("file")} skipped.";
            StatusText = refused > 0 && series.Count == 0 ? ImportedSeries.SimulatedRefusal + skippedText
                : series.Count == 0 ? "No DICOM images found." + skippedText
                : $"Imported {series.Count} series ({images.Plural("image")}).{skippedText}"
                  + (refused > 0 ? " " + ImportedSeries.SimulatedRefusal : string.Empty);
            // Most frames were decoded during the scan; the rest (compressed, multi-frame) are decoded now, on all
            // cores, so the panes and the thumbnails never wait for a slice.
            var preload = SeriesPreloader.PreloadAsync(series, budget, _preloadCts.Token);
            PreloadTask = Task.WhenAll(PreloadTask, preload);
            ThumbnailsTask = RenderThumbnailsAsync(added);
            AnalyseImported(added);   // DCM.09
            // The slice positions (linked scrolling) are worked out on the thread pool, so opening a series never walks its frames here.
            await SlicePositionIndex.WarmAsync(series);
            if (!IsDisposed && !cts.IsCancellationRequested && ActivePane.Series is null && added.Count > 0 && Series.Contains(added[0])) OpenInPane(added[0]);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by the user (say so), or replaced by a newer import (which sets its own status).
            if (ReferenceEquals(_importCts, cts)) StatusText = ImportCancelledText;
        }
        catch (Exception e)
        {
            // Never let an unexpected file bring the app down: report it and keep what was imported before.
            StatusText = "Could not read the files: " + e.Message;
            LogService.Error("DICOM import failed.", e);
        }
        finally
        {
            if (ReferenceEquals(_importCts, cts)) IsImporting = false;
        }
    }

    /// <summary>Files or folders dropped on the page.</summary>
    public Task ImportDroppedAsync(IEnumerable<string> paths)
    {
        var list = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return list.Count == 0 || IsReadOnly ? Task.CompletedTask : ImportPathsAsync(list);
    }

    /// <summary>How many thumbnails are decoded at once (DCM-05): half the cores, 2 to 4.</summary>
    internal static int ThumbnailParallelism => Math.Clamp(Environment.ProcessorCount / 2, 2, 4);

    /// <summary>
    /// Draws the thumbnails of <paramref name="items"/> several at a time (DCM-05), in list order so the rows at the top come first;
    /// each row shows a skeleton tile until its own thumbnail is drawn (<see cref="ImportedSeriesItem.IsThumbnailPending"/>).
    /// </summary>
    private async Task RenderThumbnailsAsync(IReadOnlyList<ImportedSeriesItem> items)
    {
        foreach (var item in items) item.IsThumbnailPending = true;
        using var gate = new SemaphoreSlim(ThumbnailParallelism);
        await Task.WhenAll(items.Select(async item =>
        {
            await gate.WaitAsync();
            try
            {
                if (await Task.Run(() => DecodeThumbnail(item.Series)) is { } t)
                {
                    item.ThumbnailFrame = t.Frame;
                    item.ThumbnailWindow = t.Window;
                    RefreshThumbnail(item);
                }
            }
            finally
            {
                gate.Release();
                item.IsThumbnailPending = false;
            }
        }).ToList());
    }

    /// <summary>The downsampled middle frame of a series and its default window; null when it cannot be decoded.</summary>
    private static (ImageFrame Frame, WindowLevel Window)? DecodeThumbnail(ImportedSeries s)
    {
        try
        {
            var middle = s.FrameCount / 2;
            var (header, frame) = s.FrameAt(middle);
            var f = (SeriesPreloader.FramesOf(s).Get(middle) ?? DicomPixelLoader.Load(header, frame)).Downsample(ThumbnailSize);
            return (f, WindowLevel.Default(f));
        }
        catch (Exception e) when (e is DicomPixelException or IOException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Redraws one series' thumbnail from its kept frame, with the LUT of the first pane showing it (Grey when none
    /// does). Call on the UI thread. Does nothing until the thumbnail has been decoded.
    /// </summary>
    public void RefreshThumbnail(ImportedSeriesItem item)
    {
        if (item.ThumbnailFrame is not { } frame) return;
        var lut = PickThumbnailLut(item.Series, Panes);
        var bgra = ImageRenderer.ToBgra(frame, item.ThumbnailWindow, false, lut);
        item.Thumbnail = ToBitmap(frame.Width, frame.Height, bgra);
    }

    /// <summary>The LUT a series' thumbnail is drawn with: the LUT of the first pane showing the series, else Grey.</summary>
    internal static ColourLut PickThumbnailLut(ImportedSeries series, IEnumerable<ViewerPaneViewModel> panes) =>
        panes.FirstOrDefault(p => ReferenceEquals(p.Series, series))?.Lut ?? ColourLuts.Grey;

    private void OnPanesCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (ViewerPaneViewModel pane in e.OldItems) UnwatchPane(pane);
        if (e.NewItems is not null)
            foreach (ViewerPaneViewModel pane in e.NewItems) WatchPane(pane);
    }

    private void WatchPane(ViewerPaneViewModel pane)
    {
        pane.PropertyChanged += OnThumbnailPanePropertyChanged;
        _paneSeries[pane] = pane.Series;
    }

    /// <summary>A pane that leaves the page stops showing its series: that series' thumbnail goes back to Grey.</summary>
    private void UnwatchPane(ViewerPaneViewModel pane)
    {
        pane.PropertyChanged -= OnThumbnailPanePropertyChanged;
        if (_paneSeries.Remove(pane, out var shown) && shown is not null) RefreshThumbnailsOf(shown);
    }

    /// <summary>A pane's LUT or shown series changed: redraw the thumbnails it affects (the old and the new series).</summary>
    private void OnThumbnailPanePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not ViewerPaneViewModel pane) return;
        if (e.PropertyName == nameof(ViewerPaneViewModel.Series))
        {
            _paneSeries.TryGetValue(pane, out var before);
            _paneSeries[pane] = pane.Series;
            if (before is not null) RefreshThumbnailsOf(before);
            if (pane.Series is not null) RefreshThumbnailsOf(pane.Series);
        }
        else if (e.PropertyName == nameof(ViewerPaneViewModel.Lut) && pane.Series is not null)
        {
            RefreshThumbnailsOf(pane.Series);
        }
    }

    private void RefreshThumbnailsOf(ImportedSeries series)
    {
        foreach (var item in Series.Where(i => ReferenceEquals(i.Series, series)).ToList()) RefreshThumbnail(item);
    }

    /// <summary>A bitmap from premultiplied BGRA bytes.</summary>
    internal static WriteableBitmap ToBitmap(int width, int height, byte[] bgra)
    {
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bitmap.Lock();
        for (var y = 0; y < height; y++)
            Marshal.Copy(bgra, y * width * 4, fb.Address + y * fb.RowBytes, width * 4);
        return bitmap;
    }

    /// <summary>Shows a series in <paramref name="pane"/> (the active pane by default).</summary>
    public void OpenInPane(ImportedSeriesItem item, ViewerPaneViewModel? pane = null)
    {
        pane ??= ActivePane;
        FlushAnnotations();
        pane.Load(item.Series);
        ForgetMprIfUnused();
        ActivePane = pane;
    }

    /// <summary>
    /// Opens a series dragged from the series list into <paramref name="pane"/>. Returns false and changes nothing when
    /// the series is no longer imported (it was removed or re-imported during the drag) or the pane is no longer on the page.
    /// </summary>
    public bool DropSeries(ImportedSeriesItem item, ViewerPaneViewModel pane)
    {
        if (!Series.Contains(item) || !Panes.Contains(pane)) return false;
        OpenInPane(item, pane);
        return true;
    }

    // ------------------------------------------------------------------ series picker

    /// <summary>The series picker's rows: every imported series, each followed by its slice rows while it is expanded.</summary>
    public ObservableCollection<SeriesPickerRow> PickerRows { get; } = new();

    /// <summary>The imported series shown in the active pane (null when it shows none, or a saved series).</summary>
    public ImportedSeriesItem? ActiveSeriesItem =>
        ActivePane.Series is { } shown ? Series.FirstOrDefault(i => ReferenceEquals(i.Series, shown)) : null;

    /// <summary>Keeps the picker in step with the series list: a removed or replaced series loses its slice rows.</summary>
    private void OnSeriesCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (var old in e.OldItems.OfType<ImportedSeriesItem>())
                if (!Series.Contains(old)) old.IsExpanded = false;
        PickerRows.Clear();
        foreach (var item in Series)
        {
            PickerRows.Add(new SeriesRow(item));
            if (item.IsExpanded)
                foreach (var row in SliceRowsOf(item)) PickerRows.Add(row);
        }
        OnPropertyChanged(nameof(ActiveSeriesItem));
        OnPropertyChanged(nameof(HasNoSeries));
    }

    /// <summary>True while no series is imported (the series list is empty).</summary>
    public bool HasNoSeries => Series.Count == 0;

    /// <summary>Lists a series' slice rows under it in the series picker, or removes them.</summary>
    [RelayCommand]
    private void ToggleSeriesExpanded(ImportedSeriesItem? item)
    {
        if (item is null) return;
        var at = -1;
        for (var i = 0; i < PickerRows.Count; i++)
            if (PickerRows[i] is SeriesRow s && ReferenceEquals(s.Item, item)) { at = i; break; }
        if (at < 0) return;
        if (item.IsExpanded)
        {
            item.IsExpanded = false;
            while (at + 1 < PickerRows.Count && PickerRows[at + 1] is SliceRow slice && ReferenceEquals(slice.Item, item))
                PickerRows.RemoveAt(at + 1);
        }
        else
        {
            item.IsExpanded = true;
            var next = at + 1;
            foreach (var row in SliceRowsOf(item)) PickerRows.Insert(next++, row);
        }
    }

    /// <summary>"n / N · position mm" for every slice, from the headers already in memory (no file is read).</summary>
    private static IEnumerable<SliceRow> SliceRowsOf(ImportedSeriesItem item)
    {
        var series = item.Series;
        var count = series.FrameCount;
        var c = System.Globalization.CultureInfo.CurrentCulture;
        var positions = SlicePositionIndex.Of(series);
        for (var i = 0; i < count; i++)
        {
            var position = positions[i];
            var label = position is { } z ? $"{i + 1} / {count} · {z.ToString("0.0", c)} mm" : $"{i + 1} / {count}";
            yield return new SliceRow(item, i, label);
        }
    }

    /// <summary>Shows the slice in the active pane, opening its series there first when it shows another one.</summary>
    [RelayCommand]
    private void OpenSlice(SliceRow? row)
    {
        if (row is null || !Series.Contains(row.Item)) return;
        if (!ReferenceEquals(ActivePane.Series, row.Item.Series)) OpenInPane(row.Item);
        ActivePane.ShowSlice(row.Index, notify: true);
    }

    [RelayCommand]
    private void OpenSelected()
    {
        if (SelectedSeries is not null) OpenInPane(SelectedSeries);
    }

    [RelayCommand]
    private void CancelImport() => _importCts?.Cancel();

    /// <summary>
    /// Save series (the header's secondary, Ctrl+S): opens the Save series side sheet for the active pane's series (or the one selected in
    /// the list); every imported series is listed so several can be saved together, with only that one ticked.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveToUnit))]
    private void SaveToUnit()
    {
        if ((ActivePane.Series ?? SelectedSeries?.Series) is { } chosen) OpenSaveSheet(chosen);
        else StatusText = "Import or open a series first.";
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ImportFiles()
    {
        if (TopLevelOrNull() is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import DICOM files",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("DICOM files, DICOMDIR or ZIP") { Patterns = new[] { "*.dcm", "*.dicom", "*.ima", "*.zip", "DICOMDIR", "*" } },
            },
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await ImportPathsAsync(paths);
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ImportFolder()
    {
        if (TopLevelOrNull() is not { } top) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Import a DICOM folder", AllowMultiple = true });
        var paths = folders.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await ImportPathsAsync(paths);
    }

    [RelayCommand]
    private void ClearSkipped() => Skipped.Clear();

    [RelayCommand]
    private void SetTool(string name)
    {
        if (Enum.TryParse<ViewerTool>(name, out var tool)) Tool = tool;
    }

    [RelayCommand]
    private void ApplyPreset(WindowPreset? preset)
    {
        if (preset is not null) ActivePane.SetWindow(preset.Value, notify: true);
    }

    [RelayCommand]
    private void ToggleInvert() => ActivePane.Invert = !ActivePane.Invert;

    [RelayCommand]
    private void ResetView() => ActivePane.ResetView();

    [RelayCommand]
    private void ToggleCine() => ActivePane.ToggleCine();

    /// <summary>The colour LUTs the viewer offers, grey first.</summary>
    public IReadOnlyList<ColourLut> LutOptions { get; } = ColourLuts.All;

    /// <summary>The active pane's colour LUT. Setting it changes the active pane only.</summary>
    public ColourLut SelectedLut
    {
        get => ActivePane.Lut;
        set { if (value is not null) ActivePane.Lut = value; }
    }

    [RelayCommand]
    private void SetLut(ColourLut? lut)
    {
        if (lut is not null) SelectedLut = lut;
    }

    /// <summary>The active pane's LUT changes: the ribbon and the context menu show the new one.</summary>
    private void OnActivePaneLutChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewerPaneViewModel.Lut)) OnPropertyChanged(nameof(SelectedLut));
        OnActivePaneSavedSeriesChanged(e);
    }

    private static TopLevel? TopLevelOrNull() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } w } ? TopLevel.GetTopLevel(w) : null;

    /// <summary>True once <see cref="Dispose"/> has run; a second call does nothing.</summary>
    public bool IsDisposed { get; private set; }

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        WindowPresetManager.Changed -= OnCustomPresetsChanged;
        _focusedReadings.Changed -= OnFocusedReadingChanged;
        PhantomAnalysis.Dispose();
        Compare.Dispose();
        FollowListener(null);
        _qualityCts?.Cancel();
        _qualityCts?.Dispose();
        // The side panel window shares this view model: close it first, so it never shows a disposed page.
        if (SidePanelMode == SidePanelMode.PoppedOut) SidePanelWindowCloseRequested?.Invoke(this, EventArgs.Empty);
        _importCts?.Cancel();
        _preloadCts.Cancel();
        // The reads that may still hold an extracted file open; the temp folders go once they have stopped.
        var readers = Task.WhenAll(new[] { PreloadTask, ThumbnailsTask }.Concat(Panes.Select(p => p.LoadTask)));
        foreach (var item in Series) SeriesPreloader.FramesOf(item.Series).Clear();   // the decoded frames are large
        FlushAnnotations();
        Panes.CollectionChanged -= OnPanesCollectionChanged;
        foreach (var p in Panes)
        {
            Detach(p);
            p.PropertyChanged -= OnThumbnailPanePropertyChanged;
            p.Dispose();
        }
        _paneSeries.Clear();
        var leftover = _tempFolders.Where(f => !Cleanup.TryDeleteFolder(f, log: false) && Directory.Exists(f)).ToList();
        _tempFolders.Clear();
        if (leftover.Count > 0) TempCleanupTask = DeleteWhenReadersStopAsync(leftover, readers);
    }

    /// <summary>
    /// Deletes folders a background read still held open at Dispose: waits (at most 30 s) for the reads to stop, then tries
    /// a few times, 200 ms apart. Never throws; a folder that still cannot go is logged.
    /// </summary>
    private static async Task DeleteWhenReadersStopAsync(IReadOnlyList<string> folders, Task readers)
    {
        await Task.WhenAny(readers, Task.Delay(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var left = folders.Where(Directory.Exists).ToList();
            if (left.Count == 0) return;
            foreach (var folder in left) Cleanup.TryDeleteFolder(folder, "the extracted ZIP folder", log: attempt == 5);
            if (attempt < 5) await Task.Delay(200).ConfigureAwait(false);
        }
    }

    private static void DeleteFolders(IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            Cleanup.TryDeleteFolder(folder);
        }
    }
}
