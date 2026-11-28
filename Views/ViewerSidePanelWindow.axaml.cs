using System;
using Avalonia;
using Avalonia.Controls;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The side panel window: the DICOM Viewer's side panel (Measurements, Profile, Header) in its own window, so it can be
/// made larger or moved to another monitor. It shares the page's view model and never disposes it; the page's view
/// opens and closes it, and puts the side panel back when it closes.
/// </summary>
public partial class ViewerSidePanelWindow : ShadUI.Window
{
    /// <summary>Initial and minimum content size at the 2560 × 1440 reference canvas; the window uses these times the UI scale.</summary>
    public const double InitialWidth = 720;
    public const double InitialHeight = 800;
    public const double MinContentWidth = 420;
    public const double MinContentHeight = 360;

    public ViewerSidePanelWindow()
    {
        InitializeComponent();
        // Content is scaled like the main window's, so the minimum size grows and shrinks with it.
        UiScaleService.FollowScale(this, ScaleHost, ApplyMinimumSize);
        // The screen is only known once the window is shown, so the cap is applied again then.
        Opened += (_, _) => ApplyMinimumSize(UiScaleService.CurrentScale);
        ViewerFileDrop.Attach(this, () => DataContext as DicomViewerViewModel);
    }

    /// <summary>The minimum size at <paramref name="scale"/>, capped to the working area of the screen the window (or its owner) is on.</summary>
    private void ApplyMinimumSize(double scale)
    {
        var screen = (IsVisible ? Screens.ScreenFromWindow(this) : null)
                     ?? (Owner is Window owner ? owner.Screens.ScreenFromWindow(owner) : null);
        var (width, height) = MinimumSize(screen?.WorkingArea.Size, screen?.Scaling ?? 1, scale);
        MinWidth = width;
        MinHeight = height;
    }

    /// <summary>
    /// 420 × 360 of content times <paramref name="uiScale"/>, but never larger than the screen's working area (with the
    /// same room for the title bar as the initial size the window opens at), so a large UI scale can't push the window
    /// off screen. Without a screen the scaled size is used as it is.
    /// </summary>
    internal static (double Width, double Height) MinimumSize(PixelSize? workingArea, double scaling, double uiScale)
    {
        var width = MinContentWidth * uiScale;
        var height = MinContentHeight * uiScale;
        return workingArea is { } area ? CapToWorkingArea(width, height, area, scaling) : (width, height);
    }

    /// <summary>Room left for the title bar when a window is capped to the working area.</summary>
    private const double TitleBarAllowance = 48;

    /// <summary>The size capped to the working area (in device-independent units) less the title bar; unchanged when the scaling is unknown.</summary>
    private static (double Width, double Height) CapToWorkingArea(double width, double height, PixelSize area, double scaling) =>
        scaling > 0
            ? (Math.Min(width, area.Width / scaling), Math.Min(height, area.Height / scaling - TitleBarAllowance))
            : (width, height);

    /// <summary>The side panel shown in this window (null once it has been taken back).</summary>
    public Control? SidePanel
    {
        get => PanelHost.Content as Control;
        set => PanelHost.Content = value;
    }

    /// <summary>
    /// Shows <paramref name="panel"/> in a new side panel window over <paramref name="owner"/> (the main window, or the
    /// hosting viewer window): 720 × 800 of content times the UI scale, capped to the working area, at the right edge of
    /// the owner.
    /// </summary>
    public static ViewerSidePanelWindow Show(Window owner, DicomViewerViewModel vm, Control panel)
    {
        var window = new ViewerSidePanelWindow { DataContext = vm };
        window.SidePanel = panel;

        var screen = owner.Screens.ScreenFromWindow(owner);
        var scaling = screen?.Scaling ?? 1;
        var width = InitialWidth * UiScaleService.CurrentScale;
        var height = InitialHeight * UiScaleService.CurrentScale;
        if (screen is not null) (width, height) = CapToWorkingArea(width, height, screen.WorkingArea.Size, scaling);
        window.Width = Math.Max(window.MinWidth, width);
        window.Height = Math.Max(window.MinHeight, height);

        var size = new PixelSize((int)(window.Width * scaling), (int)(window.Height * scaling));
        var ownerRight = owner.Position.X + (int)(owner.Bounds.Width * scaling);
        var wanted = new PixelPoint(ownerRight - size.Width, owner.Position.Y);
        window.Position = screen is null ? wanted : ClampToWorkingArea(wanted, size, screen.WorkingArea);

        window.Show(owner);
        return window;
    }

    /// <summary>
    /// Moves <paramref name="position"/> so a window of <paramref name="size"/> lies inside <paramref name="workingArea"/>
    /// (its top-left corner stays inside when the window is larger than the area).
    /// </summary>
    internal static PixelPoint ClampToWorkingArea(PixelPoint position, PixelSize size, PixelRect workingArea)
    {
        var x = Math.Max(workingArea.X, Math.Min(position.X, workingArea.Right - size.Width));
        var y = Math.Max(workingArea.Y, Math.Min(position.Y, workingArea.Bottom - size.Height));
        return new PixelPoint(x, y);
    }
}
