using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input;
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
/// A tool of the viewer: the one definition that the ribbon's Tools group (Home tab, icon above label) and the viewer
/// context menu's "Choose tool" submenu both read, in this order. <paramref name="StartsGroup"/> draws a divider before
/// it (navigate, measure, region and other tools); <paramref name="Shortcut"/> is the key that chooses it, if any,
/// shown in the ribbon tooltip and as the menu item's shortcut hint.
/// </summary>
public sealed record ToolOption(ViewerTool Tool, string Label, string Tip, LucideIconKind Icon, bool StartsGroup = false,
    KeyGesture? Shortcut = null)
{
    /// <summary>The ribbon tooltip (and so the accessible name): the tip, then the shortcut in brackets.</summary>
    public string ToolTipText => ViewerShortcuts.WithShortcut(Tip, Shortcut);
}

// Ribbon tools, the side panel's Measurements, Profile and Header tabs.
public sealed partial class DicomViewerViewModel
{
    public IReadOnlyList<ToolOption> ToolOptions { get; } = new[]
    {
        new ToolOption(ViewerTool.Pointer, "Select", "Select and move measurements", LucideIconKind.MousePointer2,
            Shortcut: ViewerShortcuts.ForTool(ViewerTool.Pointer)),
        new ToolOption(ViewerTool.Pan, "Pan", "Drag to move the image (or right-drag with any tool)", LucideIconKind.Hand, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Pan)),
        new ToolOption(ViewerTool.Zoom, "Zoom", "Drag up or down to zoom (or Ctrl + wheel)", LucideIconKind.ZoomIn, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Zoom)),
        new ToolOption(ViewerTool.Distance, "Distance", "Length between two points", LucideIconKind.Ruler, StartsGroup: true, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Distance)),
        new ToolOption(ViewerTool.Angle, "Angle", "Draw one arm to the vertex, then click the end of the other arm", LucideIconKind.Triangle, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Angle)),
        new ToolOption(ViewerTool.Ellipse, "Ellipse", "Elliptical ROI: mean, SD, area", LucideIconKind.Circle, StartsGroup: true, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Ellipse)),
        new ToolOption(ViewerTool.Rectangle, "Rectangle", "Rectangular ROI: mean, SD, area", LucideIconKind.Square, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Rectangle)),
        new ToolOption(ViewerTool.Freehand, "Freehand", "Freehand ROI: drag around the region", LucideIconKind.PenLine, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Freehand)),
        new ToolOption(ViewerTool.Profile, "Profile", "Line profile with FWHM (Profile tab)", LucideIconKind.Activity, StartsGroup: true, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Profile)),
        new ToolOption(ViewerTool.Probe, "Probe", "Pixel value at a point", LucideIconKind.Crosshair, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Probe)),
        new ToolOption(ViewerTool.Text, "Text", "A note on the image (edit it in the Measurements tab)", LucideIconKind.Type, Shortcut: ViewerShortcuts.ForTool(ViewerTool.Text)),
    };

    [ObservableProperty] private ToolOption? _selectedToolOption;

    /// <summary>The ribbon's selected tab (0 Home, 1 Layout, 2 Image; see <see cref="ViewerRibbonLayout"/>).</summary>
    [ObservableProperty] private int _selectedRibbonTab;

    /// <summary>True when the ribbon shows only its tab strip (the 72 px row of ribbon groups is hidden).</summary>
    [ObservableProperty] private bool _isRibbonMinimised;

    public string RibbonToggleTip => IsRibbonMinimised ? "Show the ribbon" : "Hide the ribbon";

    partial void OnIsRibbonMinimisedChanged(bool value) => OnPropertyChanged(nameof(RibbonToggleTip));

    /// <summary>Choosing a tab while the ribbon is hidden shows it again.</summary>
    partial void OnSelectedRibbonTabChanged(int value) => IsRibbonMinimised = false;

    /// <summary>True when image text is drawn over the panes (corner text, measurement labels, orientation letters, scale bar).</summary>
    [ObservableProperty] private bool _showImageText = true;

    [RelayCommand]
    private void ToggleImageText() => ShowImageText = !ShowImageText;

    [RelayCommand]
    private void ToggleRibbon() => IsRibbonMinimised = !IsRibbonMinimised;

    /// <summary>
    /// The side panel's selected tab. A viewer window has no Series tab, so choosing Series there selects
    /// Measurements instead.
    /// </summary>
    [ObservableProperty] private SidePanelTab _selectedSideTab = SidePanelTab.Series;

    /// <summary>The side panel's tabs in the order the tab strip shows them: Series, Measurements, Header, Profile, then Phantom analysis.</summary>
    public static IReadOnlyList<SidePanelTab> SideTabOrder => SideTabs;

    private static readonly SidePanelTab[] SideTabs =
        { SidePanelTab.Series, SidePanelTab.Measurements, SidePanelTab.Header, SidePanelTab.Profile, SidePanelTab.PhantomAnalysis };

    /// <summary>The selected side panel tab as its position in the tab strip (<see cref="SideTabOrder"/>).</summary>
    public int SelectedSideTabIndex
    {
        get => Array.IndexOf(SideTabs, SelectedSideTab);
        set { if (value >= 0 && value < SideTabs.Length) SelectedSideTab = SideTabs[value]; }
    }

    partial void OnSelectedSideTabChanged(SidePanelTab value)
    {
        if (IsHosted && value == SidePanelTab.Series)
        {
            SelectedSideTab = SidePanelTab.Measurements;
            return;
        }
        OnPropertyChanged(nameof(SelectedSideTabIndex));
        if (value == SidePanelTab.PhantomAnalysis) PhantomAnalysis.IsActive = true;
        HeaderViewChanged();
    }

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
        OnPropertyChanged(nameof(ShowsPopOut));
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
        ActivePane.HasSeries ? $"{ActivePane.Title} · Side panel" : "Side panel";

    /// <summary>Moves the side panel into its own window.</summary>
    [RelayCommand]
    private void PopOutSidePanel()
    {
        if (IsDisposed || !CanPopOutSidePanel || SidePanelMode == SidePanelMode.PoppedOut) return;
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
        pane.EmptyText = EmptyPaneText;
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
            // PositionText is set after SliceIndex (and after the frame decodes), so the summary follows both.
            case nameof(ViewerPaneViewModel.SliceIndex) or nameof(ViewerPaneViewModel.PositionText):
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
