using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The DICOM Viewer's side panel: the Measurements, Profile and Header tabs for the active pane. It takes the page's
/// data context; the selected tab is kept on the view model so the panel can be moved without losing its place.
/// </summary>
public partial class ViewerSidePanelView : UserControl
{
    public ViewerSidePanelView() => InitializeComponent();
}
