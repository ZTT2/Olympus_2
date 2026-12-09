using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The preview pane of the report designer: the test session picker, the Client Copy tick, Refresh Preview and the rendered report page by page.
/// All behaviour is in <c>ReportPreviewViewModel</c>; the pane only passes Ctrl with the mouse wheel on to the viewer's zoom.
/// </summary>
public partial class ReportPreviewPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public ReportPreviewPane()
    {
        InitializeComponent();
        // Tunnel: the scroll viewer would otherwise scroll on the wheel before the page could zoom.
        PreviewScroll.AddHandler(PointerWheelChangedEvent, OnPreviewWheel, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Holding the middle mouse button and dragging moves a zoomed page about.
        Controls.MiddleDragPan.Attach(PreviewScroll);
        // The toolbar's Fit Width fills the page area: the preview is told its width whenever it changes.
        PreviewScroll.SizeChanged += (_, e) =>
        {
            if (DataContext is ReportPreviewViewModel preview) preview.ViewportWidth = e.NewSize.Width;
        };
    }

    private void OnPreviewWheel(object? sender, PointerWheelEventArgs e)
    {
        if (ZoomByWheel(e.Delta.Y, e.KeyModifiers)) e.Handled = true;
    }

    /// <summary>
    /// Zooms the page one step for a mouse wheel movement made with Ctrl (or Cmd) held: in when the wheel turns away from the user,
    /// out when it turns towards them. False (and no change) without the key or without a preview, so the wheel scrolls as usual.
    /// </summary>
    internal bool ZoomByWheel(double wheelDelta, KeyModifiers modifiers)
    {
        if ((modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 || wheelDelta == 0) return false;
        if (DataContext is not ReportPreviewViewModel { Viewer: { } viewer }) return false;
        (wheelDelta > 0 ? viewer.ZoomInCommand : viewer.ZoomOutCommand).Execute(null);
        return true;
    }
}
