using System;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>
/// Compare two image panes (shared block #25, generic over any two <see cref="ViewerPaneViewModel"/>s): side by side, a
/// difference image in a third pane (<see cref="DifferencePane"/>, current − reference), blink (the first pane switches between
/// the two images in place) or swipe (a sliding divider). Used by the DICOM Viewer's 1 × 2 layout (DCM.03, DCM.11); Sim Rad's
/// study compare (SRD.18) gives it its own two panes. It has no reference to its owner (D52): the owner sets the panes.
/// </summary>
public sealed partial class ImageCompareViewModel : ObservableObject, IDisposable
{
    private ViewerPaneViewModel? _first, _second;
    private DispatcherTimer? _blink;

    /// <summary>How often blink switches the image, ms.</summary>
    public const int BlinkIntervalMs = 600;

    [ObservableProperty] private ImageCompareMode _mode = ImageCompareMode.SideBySide;

    /// <summary>Where the swipe divider sits, as a fraction of the first pane's image width.</summary>
    [ObservableProperty] private double _swipeFraction = 0.5;

    /// <summary>True while blink shows the second pane's image in the first pane.</summary>
    [ObservableProperty] private bool _blinkShowsSecond;

    /// <summary>The half-range of the difference scale (±, in the images' units); null until the first difference picks a default.</summary>
    [ObservableProperty] private decimal? _differenceRange;

    /// <summary>"Mean Δ +0.8 HU · max |Δ| 6.2 HU" of the difference image shown; empty when there is none.</summary>
    [ObservableProperty] private string _differenceSummary = string.Empty;

    /// <summary>The pane that shows the difference image (not one of the compared panes; nothing can be opened in it).</summary>
    public ViewerPaneViewModel DifferencePane { get; } = new() { EmptyText = DifferenceHint };

    /// <summary>What the difference pane says while there is no difference image.</summary>
    public const string DifferenceHint = "The difference image shows when both panes show an image.";

    /// <summary>Raised when what the first pane draws for blink or swipe changes (the mode, the divider, a pane's frame or window).</summary>
    public event EventHandler? Changed;

    /// <summary>The first (current) pane: blink and swipe draw in it.</summary>
    public ViewerPaneViewModel? First => _first;

    /// <summary>The second (reference) pane.</summary>
    public ViewerPaneViewModel? Second => _second;

    /// <summary>True when the mode draws something (not side by side) and both panes show an image.</summary>
    public bool IsActive => Mode != ImageCompareMode.SideBySide && _first?.Frame is not null && _second?.Frame is not null;

    public bool IsDifference => Mode == ImageCompareMode.Difference;
    public bool IsBlink => Mode == ImageCompareMode.Blink;
    public bool IsSwipe => Mode == ImageCompareMode.Swipe;
    public bool IsSideBySide => Mode == ImageCompareMode.SideBySide;

    /// <summary>The pane whose image <paramref name="pane"/> draws over itself for blink or swipe; null when it draws none.</summary>
    public ViewerPaneViewModel? OverlayFor(ViewerPaneViewModel? pane) =>
        pane is not null && ReferenceEquals(pane, _first) && Mode is ImageCompareMode.Blink or ImageCompareMode.Swipe ? _second : null;

    /// <summary>Sets the two compared panes (null to stop comparing).</summary>
    public void SetPanes(ViewerPaneViewModel? first, ViewerPaneViewModel? second)
    {
        if (ReferenceEquals(first, _first) && ReferenceEquals(second, _second)) return;
        Watch(_first, false); Watch(_second, false);
        _first = first; _second = second;
        Watch(_first, true); Watch(_second, true);
        if (first is null || second is null) Mode = ImageCompareMode.SideBySide;
        Refresh();
    }

    private void Watch(ViewerPaneViewModel? pane, bool listen)
    {
        if (pane is null) return;
        pane.PropertyChanged -= OnPanePropertyChanged;
        if (listen) pane.PropertyChanged += OnPanePropertyChanged;
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ViewerPaneViewModel.Frame) or nameof(ViewerPaneViewModel.Window) or nameof(ViewerPaneViewModel.Lut)
            or nameof(ViewerPaneViewModel.Invert) or nameof(ViewerPaneViewModel.IsFrameCurrent))
            Refresh();
    }

    [RelayCommand]
    private void SetMode(string? name)
    {
        if (Enum.TryParse<ImageCompareMode>(name, out var mode)) Mode = Mode == mode && mode != ImageCompareMode.SideBySide ? ImageCompareMode.SideBySide : mode;
    }

    partial void OnModeChanged(ImageCompareMode value)
    {
        OnPropertyChanged(nameof(IsDifference));
        OnPropertyChanged(nameof(IsBlink));
        OnPropertyChanged(nameof(IsSwipe));
        OnPropertyChanged(nameof(IsSideBySide));
        if (value == ImageCompareMode.Blink) StartBlink(); else StopBlink();
        Refresh();
    }

    partial void OnSwipeFractionChanged(double value)
    {
        var clamped = Math.Clamp(value, 0, 1);
        if (clamped != value) { SwipeFraction = clamped; return; }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnBlinkShowsSecondChanged(bool value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnDifferenceRangeChanged(decimal? value) => RefreshDifference();

    private void StartBlink()
    {
        StopBlink();
        _blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(BlinkIntervalMs) };
        _blink.Tick += (_, _) => BlinkShowsSecond = !BlinkShowsSecond;
        _blink.Start();
    }

    private void StopBlink()
    {
        _blink?.Stop();
        _blink = null;
        BlinkShowsSecond = false;
    }

    /// <summary>Recomputes the difference image (in Difference mode) and tells the canvases to redraw.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(IsActive));
        RefreshDifference();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshDifference()
    {
        if (Mode != ImageCompareMode.Difference || _first is not { IsFrameCurrent: true, Frame: { } a } || _second is not { IsFrameCurrent: true, Frame: { } b })
        {
            DifferencePane.ClearComputedFrame();
            DifferencePane.EmptyText = DifferenceHint;
            DifferenceSummary = string.Empty;
            return;
        }
        var diff = ImageDifference.Difference(a, b);
        DifferenceRange ??= (decimal)ImageDifference.DefaultRange(b);
        DifferencePane.ShowComputedFrame(diff, ImageDifference.Window((double)DifferenceRange.Value), ImageDifference.Lut,
            $"Difference · {_first.Title} − {_second.Title}");
        var c = CultureInfo.CurrentCulture;
        var units = a.Units.Length > 0 ? " " + a.Units : string.Empty;
        DifferenceSummary = ImageDifference.Stats(diff) is { } s
            ? $"Mean Δ {s.Mean.ToString("+0.0;-0.0;0.0", c)}{units} · SD {s.StandardDeviation.ToString("0.0", c)} · max |Δ| {s.MaxAbs.ToString("0.0", c)}{units}"
            : string.Empty;
    }

    public void Dispose()
    {
        StopBlink();
        SetPanes(null, null);
        DifferencePane.Dispose();
    }
}
