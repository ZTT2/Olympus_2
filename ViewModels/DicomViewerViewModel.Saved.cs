using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// How a viewer hosted outside the DICOM Viewer page behaves: <paramref name="ReadOnly"/> hides import, *Save series…*,
/// *Key image* and *Set as baseline* (clients); <paramref name="SaveAnnotations"/> saves measurements drawn on a
/// saved image series.
/// </summary>
public sealed record ViewerHostOptions(bool ReadOnly, bool SaveAnnotations)
{
    /// <summary>The DICOM Viewer page: everything allowed.</summary>
    public static readonly ViewerHostOptions Page = new(false, true);

    /// <summary>
    /// Hosted inside a page (the Simulation study screen) rather than in a viewer window: on top of what every hosted
    /// viewer hides (the Series tab and import), the side panel's Pop out is hidden, also after a pop-out closes.
    /// </summary>
    public bool InPage { get; init; }

    /// <summary>The viewer's own chrome: its ribbon and side panel (<see cref="ViewerChrome.Full"/>, the default) or neither.</summary>
    public ViewerChrome Chrome { get; init; } = ViewerChrome.Full;
}

/// <summary>How much of its own chrome a hosted viewer shows.</summary>
public enum ViewerChrome
{
    /// <summary>The ribbon (Home, Layout, Image), the status line and the side panel, as on the DICOM Viewer page.</summary>
    Full,
    /// <summary>
    /// Panes only (the status line over them): a Simulation workspace places its own small toolbar and puts the side
    /// panel in its drawer, so no node, cell or gantry shows a full viewer ribbon.
    /// </summary>
    Compact
}

// Saved image series in the viewer: opening them, saving their annotations, key images and baselines.
public sealed partial class DicomViewerViewModel
{
    public const string MissingFilesMessage = "Some files of this series are missing.";

    /// <summary>The status line when a saved series' stored folder is not its own folder (<see cref="ImageSeriesManager.SeriesFolder"/>).</summary>
    public const string NotASeriesFolderMessage =
        "This series' images are not shown: its stored folder is not the series' own folder in the Olympus data folder.";

    /// <summary>
    /// Shown when a file of a saved series is missing: the pane's slice numbers then differ from the saved ones, so
    /// measurements and key images are shown but changes aren't saved (D115).
    /// </summary>
    public const string ShiftedSlicesMessage = "Some files of this series are missing, so changes to measurements and key images aren't saved.";

    /// <summary>How long after the last change measurements on a saved series are written.</summary>
    public static TimeSpan AnnotationSaveDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    private readonly HashSet<(ViewerPaneViewModel Pane, int SeriesId, int Slice)> _dirtySlices = new();
    private CancellationTokenSource? _annotationDelay;

    /// <summary>The account signed in when this viewer opened (null: nobody, e.g. the test suite).</summary>
    private readonly int? _openedByUserId = GlobalConfig.currentUser?.UserId;

    /// <summary>
    /// Shown when a save is refused because the account that opened the viewer is no longer signed in (sign-out closes
    /// viewer windows; this stops any write that still arrives later).
    /// </summary>
    public const string SignedOutMessage = "Changes aren't saved: the account that opened this viewer has signed out.";

    /// <summary>True while the account that opened this viewer is still the signed-in one.</summary>
    private bool OpenedBySignedInAccount()
    {
        if (GlobalConfig.currentUser?.UserId == _openedByUserId) return true;
        StatusText = SignedOutMessage;
        return false;
    }

    /// <summary>A viewer for saved image series (Equipment Manager, testing dialog, follow-ups, Daily QC, Client Report Viewer).</summary>
    public DicomViewerViewModel(ViewerHostOptions options) : this()
    {
        Options = options;
        IsHosted = true;
        SelectedSideTab = SidePanelTab.Measurements;
    }

    public ViewerHostOptions Options { get; } = ViewerHostOptions.Page;

    /// <summary>True in a <see cref="Views.DicomViewerWindow"/> (no series list or import).</summary>
    public bool IsHosted { get; }

    public bool IsReadOnly => Options.ReadOnly;

    public bool CanEdit => !Options.ReadOnly;

    /// <summary>
    /// *Save series…* is offered: the viewer can edit and the signed-in account may change unit data. A trainee imports and views
    /// images but saves none to a unit (D163); nobody signed in (the test suite) may.
    /// </summary>
    public bool CanSaveToUnit => CanEdit && (GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user));

    /// <summary>The viewer's ribbon row (and its status line) is shown: the Full chrome, unless its host carries the ribbon tabs itself.</summary>
    public bool ShowsRibbon => Options.Chrome == ViewerChrome.Full && !IsRibbonHostedOutside;

    /// <summary>
    /// The side panel sits beside the panes: the Full chrome (a Compact host places it itself); a host that carries the ribbon also
    /// carries the side panel's toggle (<see cref="IsSidePanelOpen"/>).
    /// </summary>
    public bool ShowsSidePanel => Options.Chrome == ViewerChrome.Full && (!IsRibbonHostedOutside || IsSidePanelOpen);

    /// <summary>The side panel may pop out into its own window: everywhere but inside a page (<see cref="ViewerHostOptions.InPage"/>).</summary>
    public bool CanPopOutSidePanel => !Options.InPage;

    /// <summary>Pop out is offered: it may pop out and it is not out now. Stays hidden in a page, also after a pop-out closes.</summary>
    public bool ShowsPopOut => CanPopOutSidePanel && !IsSidePanelPoppedOut;

    private bool CanSaveAnnotations => CanEdit && Options.SaveAnnotations;

    /// <summary>Window title when hosted: unit and scan setting of the series opened.</summary>
    [ObservableProperty] private string _hostTitle = "DICOM Viewer";

    /// <summary>The pending (debounced) save of measurements on a saved series; tests await it.</summary>
    public Task AnnotationSaveTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Shows a saved image series in <paramref name="pane"/> (the active pane by default) with its saved annotations and key
    /// images. Missing files are reported and the slices that exist are shown. Only the series' own folder is read
    /// (<see cref="ImageSeriesManager.SeriesFolder"/>): a stored folder or file row from a restored database that points
    /// elsewhere shows nothing from there. When nothing can be shown the pane keeps what it showed, and the window keeps its
    /// title, so the old images never appear under the new series' name.
    /// </summary>
    public async Task OpenSavedAsync(ImageSeries s, ViewerPaneViewModel? pane = null)
    {
        pane ??= ActivePane;
        FlushAnnotations();
        if (ImageSeriesManager.SeriesFolder(s) is not { } folder)
        {
            StatusText = NotASeriesFolderMessage;
            return;
        }
        // A series from the sync service downloads on first open (D201), and the folder is read (or its kept scan index reused,
        // DCM-07), with the progress on the pane it fills and a Cancel (the pane then keeps what it showed).
        var ct = pane.BeginOpening(OpeningTitleFor(s, pane));
        string? downloadProblem = null;
        ImportedSeries? series = null;
        int missing;
        IReadOnlyList<ImageSeriesFile> files;
        try
        {
            if (SeriesDownload.Needed(s))
            {
                StatusText = DownloadingText(0);
                downloadProblem = await SeriesDownload.RunAsync(s, new Progress<double>(f =>
                {
                    if (ct.IsCancellationRequested) return;
                    StatusText = DownloadingText(f);
                    pane.ReportDownload(f);
                }), ct);
                StatusText = downloadProblem;
            }

            files = ImageSeriesManager.Files(s.Id);
            missing = files.Count(f => ImageSeriesManager.FullPath(f) is var path && (!GlobalConfig.IsUnder(path, folder) || !File.Exists(path)));
            if (Directory.Exists(folder))
            {
                pane.ReportReading(fromIndex: false);
                (series, var fromIndex) = await SavedScanIndex.ScanAsync(s.Id, folder, ct);
                if (fromIndex) pane.ReportReading(fromIndex: true);
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = OpeningCancelledMessage;
            return;
        }
        finally
        {
            pane.EndOpening(ct);
        }
        if (series is null)
        {
            StatusText = downloadProblem ?? (missing > 0 || files.Count == 0 ? MissingFilesMessage : "This series has no images to show.");
            return;
        }
        if (ReferenceEquals(pane, ActivePane)) HostTitle = TitleFor(s);
        pane.Load(series);
        pane.RestoreSaved(s, ImageSeriesManager.Annotations(s.Id), SavedSliceMap.Build(files, series));
        foreach (var (_, a) in pane.AllAnnotations()) WatchLabel(a);
        StatusText = pane.HasShiftedSlices && CanSaveAnnotations ? ShiftedSlicesMessage
            : downloadProblem ?? (missing > 0 ? MissingFilesMessage : null);
    }

    /// <summary>The banner after the progress card's Cancel: the pane keeps what it showed.</summary>
    public const string OpeningCancelledMessage = "Opening the series was cancelled.";

    /// <summary>The pane's progress card title: "Opening the baseline" for the pane beside a test series, else "Opening the series".</summary>
    private string OpeningTitleFor(ImageSeries s, ViewerPaneViewModel pane) =>
        s.IsBaseline && !ReferenceEquals(pane, ActivePane) ? "Opening the baseline" : "Opening the series";

    /// <summary>The status line while a series downloads from the sync service: "Downloading this series from the sync service: 40 %".</summary>
    public static string DownloadingText(double fraction) =>
        $"Downloading this series from the sync service: {(int)Math.Round(Math.Clamp(fraction, 0, 1) * 100)} %";


    /// <summary>The status line when the simulated images given to <see cref="OpenSimulatedAsync"/> hold no series.</summary>
    public const string NoSimulatedImagesMessage = "No simulated images to show.";

    /// <summary>
    /// Shows simulated images (a reconstruction's folder or files) read-only in <paramref name="pane"/> (the active pane by
    /// default): the series with the most frames. It goes around the DICOM Viewer page's refusal of simulated series, which
    /// stays for the page's own import; so it is only for a read-only hosted viewer (the Simulation page, a viewer window).
    /// </summary>
    /// <exception cref="InvalidOperationException">The viewer can edit (simulated images are never edited).</exception>
    public async Task OpenSimulatedAsync(IReadOnlyList<string> paths, ViewerPaneViewModel? pane = null)
    {
        if (!IsReadOnly || !IsHosted) throw new InvalidOperationException("Simulated images open only in a read-only hosted viewer.");
        pane ??= ActivePane;
        var scan = await DicomSeriesLoader.ScanAsync(paths, null, CancellationToken.None);
        _tempFolders.AddRange(scan.TempFolders);
        var series = scan.Series.OrderByDescending(x => x.FrameCount).FirstOrDefault();
        if (series is null)
        {
            StatusText = NoSimulatedImagesMessage;
            return;
        }
        if (ReferenceEquals(pane, ActivePane)) HostTitle = $"{series.Modality} · {series.Description} · SIMULATED";
        pane.Load(series);
        StatusText = null;
    }

    private static string TitleFor(ImageSeries s)
    {
        var unit = EquipmentManager.GetUnits().FirstOrDefault(u => u.id == s.UnitId);
        var label = unit is null ? $"Unit {s.UnitId}" : $"{unit.Make} {unit.Model} ({unit.SerialNumber})";
        return $"{label} · {s.ScanSetting}";
    }

    // ------------------------------------------------------------------ saving annotations

    private void AttachSaved(ViewerPaneViewModel pane)
    {
        pane.AnnotationCompleted += OnSavedAnnotationChanged;
        pane.AnnotationMoved += OnSavedAnnotationChanged;
        pane.AnnotationRemoved += OnSavedAnnotationRemoved;
    }

    private void DetachSaved(ViewerPaneViewModel pane)
    {
        pane.AnnotationCompleted -= OnSavedAnnotationChanged;
        pane.AnnotationMoved -= OnSavedAnnotationChanged;
        pane.AnnotationRemoved -= OnSavedAnnotationRemoved;
    }

    private void OnSavedAnnotationChanged(object? sender, Annotation a)
    {
        if (sender is not ViewerPaneViewModel pane || a.MirrorOf is not null) return;
        WatchLabel(a);
        if (pane.SliceOf(a) is { } slice) MarkDirty(pane, slice);
    }

    private void OnSavedAnnotationRemoved(object? sender, Annotation a)
    {
        a.PropertyChanged -= OnAnnotationLabelChanged;
        if (sender is ViewerPaneViewModel pane && a.MirrorOf is null) MarkDirty(pane, pane.SliceIndex);
    }

    private void WatchLabel(Annotation a)
    {
        a.PropertyChanged -= OnAnnotationLabelChanged;
        a.PropertyChanged += OnAnnotationLabelChanged;
    }

    private void OnAnnotationLabelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Annotation.Label) || sender is not Annotation { MirrorOf: null } a) return;
        foreach (var pane in Panes)
            if (pane.SliceOf(a) is { } slice) MarkDirty(pane, slice);
    }

    /// <summary>Saves <paramref name="slices"/> of <paramref name="pane"/> (the Phantom analysis tab's Keep ROIs).</summary>
    internal void SaveSlices(ViewerPaneViewModel pane, IEnumerable<int> slices)
    {
        foreach (int slice in slices)
        {
            foreach (var a in pane.AnnotationsOf(slice)) WatchLabel(a); // a renamed kept ROI is saved too
            MarkDirty(pane, slice);
        }
    }

    private void MarkDirty(ViewerPaneViewModel pane, int slice)
    {
        if (!CanSaveAnnotations || pane.SavedSeries is not { } s) return;
        if (pane.HasShiftedSlices)
        {
            StatusText = ShiftedSlicesMessage;
            return;
        }
        _dirtySlices.Add((pane, s.Id, slice));
        _annotationDelay?.Cancel();
        var cts = new CancellationTokenSource();
        _annotationDelay = cts;
        AnnotationSaveTask = SaveAfterDelayAsync(cts.Token);
    }

    private async Task SaveAfterDelayAsync(CancellationToken ct)
    {
        try { await Task.Delay(AnnotationSaveDelay, ct); }
        catch (OperationCanceledException) { return; }
        FlushAnnotations();
    }

    /// <summary>Writes every slice changed since the last save now (on closing, before loading another series).</summary>
    public void FlushAnnotations()
    {
        _annotationDelay?.Cancel();
        _annotationDelay = null;
        var work = _dirtySlices.ToList();
        _dirtySlices.Clear();
        foreach (var (pane, seriesId, slice) in work)
            if (pane.SavedSeries?.Id == seriesId) SaveSlice(pane, slice);
    }

    private void SaveSlice(ViewerPaneViewModel pane, int slice)
    {
        if (pane.SavedSeries is not { } s || !OpenedBySignedInAccount()) return;
        // The pane's slice numbers differ from the saved ones: a save would put the rows on the wrong images.
        if (pane.HasShiftedSlices)
        {
            StatusText = ShiftedSlicesMessage;
            return;
        }
        var rows = pane.AnnotationsOf(slice)
            .Where(a => a.MirrorOf is null && !a.IsTransient && !(a.Kind == AnnotationKind.Angle && a.Points.Count < 3))
            .Select(a => SavedAnnotationMapper.ToSaved(s.Id, slice, a))
            .ToList();
        // The slice's key image is written only by Mark as key image (SetKeyImage): the pane's copy may be stale (A04-23).
        TryWrite(() => ImageSeriesManager.SaveAnnotations(s.Id, slice, rows), "Could not save the measurements: ",
            "Could not save image series annotations.");
    }

    /// <summary>Runs one image-series write; a refusal or database error is shown in the status text and logged.</summary>
    private bool TryWrite(Action write, string statusPrefix, string logMessage)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            StatusText = statusPrefix + e.Message;
            LogService.Warn(logMessage, e);
            return false;
        }
    }

    // ------------------------------------------------------------------ key images, baselines

    /// <summary>Marks the slice shown as a key image (or clears it), with the current window/level.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveAnnotations))]
    private void MarkAsKeyImage()
    {
        var pane = ActivePane;
        if (pane.SavedSeries is not { } s)
        {
            StatusText = "Open a saved image series to mark key images.";
            return;
        }
        if (!OpenedBySignedInAccount()) return;
        if (pane.HasShiftedSlices)
        {
            StatusText = ShiftedSlicesMessage;
            return;
        }
        if (ImageSeriesManager.IsLinkedToSignedSession(s.Id))
        {
            StatusText = ImageSeriesManager.SignedKeyImageMessage;
            return;
        }
        FlushAnnotations();
        var slice = pane.SliceIndex;
        var wasKey = pane.IsKeyImage;
        var key = wasKey ? null : SavedAnnotationMapper.KeyImage(s.Id, slice, pane.Window, showInReport: true, lut: pane.Lut);
        if (!TryWrite(() => ImageSeriesManager.SetKeyImage(s.Id, slice, key), "Could not save the key image: ", "Could not save a key image.")) return;
        pane.SetKeyImage(slice, key);
        StatusText = wasKey ? $"Slice {slice + 1} is no longer a key image." : $"Slice {slice + 1} marked as a key image.";
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void MarkAsBaseline()
    {
        if (ActivePane.SavedSeries is not { Kind: SeriesKinds.Test } s)
        {
            StatusText = "Open a saved test series to mark it as the baseline.";
            return;
        }
        if (s.IsBaseline)
        {
            StatusText = $"This series is already the baseline for {s.ScanSetting}.";
            return;
        }
        if (!OpenedBySignedInAccount()) return;
        try
        {
            ImageSeriesManager.SetBaseline(s.Id, DateTime.UtcNow);
            ActivePane.SavedSeries = ImageSeriesManager.Get(s.Id) ?? s;
            StatusText = $"Marked as the baseline for {s.ScanSetting}.";
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException)
        {
            StatusText = e.Message;
        }
    }

    /// <summary>Opens the baseline for the active pane's unit and scan setting in the pane beside it, with slices synchronised.</summary>
    [RelayCommand]
    private async Task CompareWithBaseline()
    {
        var current = ActivePane;
        if (current.SavedSeries is not { Kind: SeriesKinds.Test } s)
        {
            StatusText = "Open a saved test series to compare it with its baseline.";
            return;
        }
        var baseline = ImageSeriesManager.BaselineFor(s.UnitId, s.ScanSetting);
        if (baseline is null)
        {
            StatusText = $"No baseline for {s.ScanSetting} yet.";
            return;
        }
        if (baseline.Id == s.Id)
        {
            StatusText = $"This series is the baseline for {s.ScanSetting}.";
            return;
        }
        if (Layout == 1) Layout = 2;
        var other = Panes.First(p => !ReferenceEquals(p, current));
        SyncSlices = true;
        await OpenSavedAsync(baseline, other);
        if (other.SavedSeries?.Id == baseline.Id)
        {
            var date = (baseline.AcquisitionDate ?? baseline.CreatedAt).ToString("d MMM yyyy", CultureInfo.CurrentCulture);
            StatusText = $"Baseline of {date} shown beside this series.";
        }
    }
}
