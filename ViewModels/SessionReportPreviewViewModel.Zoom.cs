using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

// Zoom of the testing dialog's report preview (item 22): Zoom In, Zoom Out and Fit Width (buttons, Ctrl+wheel, Ctrl+= and Ctrl+-,
// Ctrl+0). The zoom is a share of the pane's width (1 = each page as wide as the pane) and stays while the test is open.
public sealed partial class SessionReportPreviewViewModel
{
    public const double MinZoom = 0.5;
    public const double MaxZoom = 4;

    /// <summary>Each Zoom In multiplies the zoom by this; each Zoom Out divides by it.</summary>
    public const double ZoomStep = 1.25;

    /// <summary>The page width as a share of the pane's width: 1 fits the width.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomText), nameof(IsFitWidth))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand), nameof(ZoomOutCommand), nameof(FitWidthCommand))]
    private double _zoom = 1;

    /// <summary>"125 %" beside the zoom buttons.</summary>
    public string ZoomText => string.Create(CultureInfo.CurrentCulture, $"{Math.Round(Zoom * 100)} %");

    /// <summary>True at the zoom that fits the pane's width.</summary>
    public bool IsFitWidth => Math.Abs(Zoom - 1) < 0.001;

    partial void OnZoomChanged(double value)
    {
        var clamped = Math.Clamp(value, MinZoom, MaxZoom);
        if (clamped != value) Zoom = clamped;
    }

    private bool CanZoomIn() => Zoom < MaxZoom;
    private bool CanZoomOut() => Zoom > MinZoom;
    private bool CanFitWidth() => !IsFitWidth;

    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => Zoom = Math.Min(MaxZoom, Zoom * ZoomStep);

    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => Zoom = Math.Max(MinZoom, Zoom / ZoomStep);

    [RelayCommand(CanExecute = nameof(CanFitWidth))]
    private void FitWidth() => Zoom = 1;
}
