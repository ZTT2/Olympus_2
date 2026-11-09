using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Lucide.Avalonia;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>
/// A tool in the ribbon's Tools group: icon above label. <paramref name="StartsGroup"/> draws a divider before it
/// (navigate, measure, region and other tools).
/// </summary>
public sealed record ToolOption(ViewerTool Tool, string Label, string Tip, LucideIconKind Icon, bool StartsGroup = false);

// Ribbon tools, the side panel's Measurements, Profile and Header tabs.
public sealed partial class DicomViewerViewModel
{
    private List<DicomTagRow> _allHeaderRows = new();
    private string? _headerPath;

    public IReadOnlyList<ToolOption> ToolOptions { get; } = new[]
    {
        new ToolOption(ViewerTool.Pointer, "Select", "Select and move measurements (Esc)", LucideIconKind.MousePointer2),
        new ToolOption(ViewerTool.Pan, "Pan", "Drag to move the image (or middle-drag with any tool)", LucideIconKind.Hand),
        new ToolOption(ViewerTool.Zoom, "Zoom", "Drag up or down to zoom (or Ctrl + wheel)", LucideIconKind.ZoomIn),
        new ToolOption(ViewerTool.Distance, "Distance", "Length between two points", LucideIconKind.Ruler, StartsGroup: true),
        new ToolOption(ViewerTool.Angle, "Angle", "Draw one arm to the vertex, then click the end of the other arm", LucideIconKind.Triangle),
        new ToolOption(ViewerTool.Ellipse, "Ellipse", "Elliptical ROI: mean, SD, area", LucideIconKind.Circle, StartsGroup: true),
        new ToolOption(ViewerTool.Rectangle, "Rectangle", "Rectangular ROI: mean, SD, area", LucideIconKind.Square),
        new ToolOption(ViewerTool.Freehand, "Freehand", "Freehand ROI: drag around the region", LucideIconKind.PenLine),
        new ToolOption(ViewerTool.Profile, "Profile", "Line profile with FWHM (Profile tab)", LucideIconKind.Activity, StartsGroup: true),
        new ToolOption(ViewerTool.Probe, "Probe", "Pixel value at a point", LucideIconKind.Crosshair),
        new ToolOption(ViewerTool.Text, "Text", "A note on the image (edit it in the Measurements tab)", LucideIconKind.Type),
    };

    [ObservableProperty] private ToolOption? _selectedToolOption;

    /// <summary>The ribbon's selected tab (0 Home, then Series on the page, Layout, Image).</summary>
    [ObservableProperty] private int _selectedRibbonTab;

    /// <summary>True when the ribbon shows only its tab strip (the 72 px row of ribbon groups is hidden).</summary>
    [ObservableProperty] private bool _isRibbonMinimised;

    public string RibbonToggleTip => IsRibbonMinimised ? "Show the ribbon" : "Hide the ribbon";

    partial void OnIsRibbonMinimisedChanged(bool value) => OnPropertyChanged(nameof(RibbonToggleTip));

    /// <summary>Choosing a tab while the ribbon is hidden shows it again.</summary>
    partial void OnSelectedRibbonTabChanged(int value) => IsRibbonMinimised = false;

    [RelayCommand]
    private void ToggleRibbon() => IsRibbonMinimised = !IsRibbonMinimised;

    public ObservableCollection<DicomTagRow> HeaderRows { get; } = new();
    public bool HasNoHeaderRows => HeaderRows.Count == 0;

    [ObservableProperty] private string _headerFilter = string.Empty;

    /// <summary>The side panel's selected tab: 0 Measurements, 1 Profile, 2 Header.</summary>
    [ObservableProperty] private int _selectedSideTab;

    /// <summary>Docked, expanded in place, or popped out into its own window.</summary>
    [ObservableProperty] private SidePanelMode _sidePanelMode = SidePanelMode.Docked;

    public bool IsSidePanelDocked => SidePanelMode == SidePanelMode.Docked;
    public bool IsSidePanelExpanded => SidePanelMode == SidePanelMode.Expanded;
    public bool IsSidePanelPoppedOut => SidePanelMode == SidePanelMode.PoppedOut;

    partial void OnSidePanelModeChanged(SidePanelMode value)
    {
        OnPropertyChanged(nameof(IsSidePanelDocked));
        OnPropertyChanged(nameof(IsSidePanelExpanded));
        OnPropertyChanged(nameof(IsSidePanelPoppedOut));
    }

    /// <summary>Expands the side panel in place, or restores its docked width. Has no effect while it is popped out.</summary>
    [RelayCommand]
    private void ToggleExpandSidePanel()
    {
        if (SidePanelMode == SidePanelMode.PoppedOut) return;
        SidePanelMode = SidePanelMode == SidePanelMode.Expanded ? SidePanelMode.Docked : SidePanelMode.Expanded;
    }

    /// <summary>
    /// Asks the view to show the side panel in a side panel window. The view opens and closes the window; the view
    /// model never touches a window, and the window never disposes the view model.
    /// </summary>
    public event EventHandler? SidePanelWindowRequested;

    /// <summary>Asks the view to close the side panel window (dock back, or the page is disposed).</summary>
    public event EventHandler? SidePanelWindowCloseRequested;

    /// <summary>The side panel window's title: the active pane's series, then what the panel shows.</summary>
    public string SidePanelWindowTitle =>
        ActivePane.HasSeries ? $"{ActivePane.Title} · Measurements and profile" : "Measurements and profile";

    /// <summary>Moves the side panel into its own window.</summary>
    [RelayCommand]
    private void PopOutSidePanel()
    {
        if (IsDisposed || SidePanelMode == SidePanelMode.PoppedOut) return;
        SidePanelMode = SidePanelMode.PoppedOut;
        SidePanelWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Puts the side panel back beside the panes at its docked width.</summary>
    [RelayCommand]
    private void DockSidePanel()
    {
        if (SidePanelMode != SidePanelMode.PoppedOut) return;
        SidePanelMode = SidePanelMode.Docked;
        SidePanelWindowCloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Reads a file's header rows (replaceable, e.g. to count reads).</summary>
    public Func<string, IReadOnlyList<DicomTagRow>> HeaderReader { get; set; } = DicomFileReader.ReadTags;

    /// <summary>The header read for the active pane's current slice.</summary>
    public Task HeaderTask { get; private set; } = Task.CompletedTask;

    [ObservableProperty] private ISeries[] _profileSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _profileXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _profileYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _profileSummary = "Draw a line with the Profile tool, then select it.";

    partial void OnSelectedToolOptionChanged(ToolOption? value)
    {
        if (value is not null && Tool != value.Tool) Tool = value.Tool;
    }

    partial void OnToolChanged(ViewerTool value)
    {
        foreach (var pane in Panes) pane.CancelPendingShape();
        var option = ToolOptions.First(o => o.Tool == value);
        if (!ReferenceEquals(SelectedToolOption, option)) SelectedToolOption = option;
    }

    /// <summary>Starts listening to a pane so the side tabs follow the active one.</summary>
    private void Attach(ViewerPaneViewModel pane)
    {
        pane.PropertyChanged += OnPanePropertyChanged;
        pane.FrameChanged += OnPaneFrameChanged;
        pane.ViewChanged += OnPaneViewChanged;
        pane.AnnotationCompleted += OnAnnotationCompleted;
        pane.AnnotationMoved += OnAnnotationMoved;
        pane.AnnotationRemoved += OnAnnotationRemoved;
        AttachSaved(pane);
    }

    private void Detach(ViewerPaneViewModel pane)
    {
        pane.PropertyChanged -= OnPanePropertyChanged;
        pane.FrameChanged -= OnPaneFrameChanged;
        pane.ViewChanged -= OnPaneViewChanged;
        pane.AnnotationCompleted -= OnAnnotationCompleted;
        pane.AnnotationMoved -= OnAnnotationMoved;
        pane.AnnotationRemoved -= OnAnnotationRemoved;
        DetachSaved(pane);
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, ActivePane)) return;
        switch (e.PropertyName)
        {
            case nameof(ViewerPaneViewModel.SliceIndex):
                RefreshHeader();
                break;
            case nameof(ViewerPaneViewModel.Series):
                RefreshHeader();
                OnPropertyChanged(nameof(SidePanelWindowTitle));
                OnPropertyChanged(nameof(ActiveSeriesItem));
                RefreshCurrentPreset();
                SavePresetCommand.NotifyCanExecuteChanged();
                break;
            case nameof(ViewerPaneViewModel.Window) or nameof(ViewerPaneViewModel.Presets):
                RefreshCurrentPreset();
                break;
            case nameof(ViewerPaneViewModel.SelectedProfile) or nameof(ViewerPaneViewModel.Selected):
                RefreshProfile();
                break;
        }
    }

    private void OnActivePaneSwitched()
    {
        RefreshHeader();
        RefreshProfile();
        OnPropertyChanged(nameof(SidePanelWindowTitle));
        OnPropertyChanged(nameof(ActiveSeriesItem));
        RefreshCurrentPreset();
        SavePresetCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void DeleteAnnotation(Annotation? annotation)
    {
        if (annotation is not null) ActivePane.Remove(annotation);
    }

    [RelayCommand]
    private void DeleteSelectedAnnotation() => ActivePane.DeleteSelected();

    // ------------------------------------------------------------------ header

    private System.Threading.CancellationTokenSource? _headerDelay;

    /// <summary>Header reads wait until scrolling pauses (150 ms), so fast scrolling reads one file, not hundreds.</summary>
    private void RefreshHeader()
    {
        var pane = ActivePane;
        string? path = null;
        if (pane.Series is { } s && pane.SliceCount > 0) path = s.FrameAt(Math.Clamp(pane.SliceIndex, 0, pane.SliceCount - 1)).Header.FilePath;
        if (path == _headerPath) return;
        _headerPath = path;
        _headerDelay?.Cancel();
        var cts = new System.Threading.CancellationTokenSource();
        _headerDelay = cts;
        HeaderTask = DelayedHeaderAsync(path, cts.Token);
    }

    private async Task DelayedHeaderAsync(string? path, System.Threading.CancellationToken ct)
    {
        try
        {
            await Task.Delay(150, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        await LoadHeaderAsync(path);
    }

    private async Task LoadHeaderAsync(string? path)
    {
        List<DicomTagRow> rows;
        if (path is null) rows = new List<DicomTagRow>();
        else
        {
            try
            {
                var reader = HeaderReader;
                rows = await Task.Run(() => reader(path).ToList());
            }
            catch (Exception e) when (e is FellowOakDicom.DicomException or System.IO.IOException or UnauthorizedAccessException)
            {
                LogService.Warn("[Olympus] Could not read the DICOM header.", e);
                rows = new List<DicomTagRow> { new("", "Could not read the header", "", e.Message) };
            }
        }
        if (path != _headerPath) return;
        _allHeaderRows = rows;
        ApplyHeaderFilter();
    }

    partial void OnHeaderFilterChanged(string value) => ApplyHeaderFilter();

    private void ApplyHeaderFilter()
    {
        var f = HeaderFilter.Trim();
        HeaderRows.Clear();
        foreach (var r in _allHeaderRows)
        {
            if (f.Length == 0 || r.Tag.Contains(f, StringComparison.OrdinalIgnoreCase) || r.Name.Contains(f, StringComparison.OrdinalIgnoreCase)
                || r.Value.Contains(f, StringComparison.OrdinalIgnoreCase))
                HeaderRows.Add(r);
        }
    }

    // ------------------------------------------------------------------ profile

    private void RefreshProfile()
    {
        var pane = ActivePane;
        if (pane.SelectedProfile is not { } p || p.Values.Count < 2)
        {
            ProfileSeries = Array.Empty<ISeries>();
            ProfileSummary = "Draw a line with the Profile tool, then select it.";
            return;
        }
        var c = CultureInfo.CurrentCulture;
        var unit = p.DistancesInMm ? "mm" : "px";
        var step = p.Distances[^1] / (p.Values.Count - 1);
        ProfileSeries = new ISeries[] { ChartStyle.Line("Profile", p.Values.Select(v => (double?)v), showPoints: false) };
        ProfileXAxes = new[] { ChartStyle.Axis(labeler: i => (i * step).ToString("0.#", c) + " " + unit) };
        ProfileYAxes = new[] { ChartStyle.Axis() };
        ProfileSummary = pane.SelectedFwhm is { } w
            ? $"FWHM {w.ToString("0.00", c)} {unit} · length {p.Distances[^1].ToString("0.0", c)} {unit}"
            : $"No FWHM (the peak touches an end) · length {p.Distances[^1].ToString("0.0", c)} {unit}";
    }
}
