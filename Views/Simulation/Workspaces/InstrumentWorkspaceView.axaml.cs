using Avalonia.Controls;

namespace Olympus_2.Views.Simulation.Workspaces;

/// <summary>
/// The Instrument console workspace of the study screen (see <see cref="ViewModels.Simulation.Workspaces.InstrumentWorkspaceViewModel"/>);
/// arrangement only: a tool chosen in the viewer's ribbon tabs above the image gives the viewer's active pane the focus, as it does in the
/// viewer's own ribbon.
/// </summary>
public partial class InstrumentWorkspaceView : UserControl
{
    public InstrumentWorkspaceView()
    {
        InitializeComponent();
        ViewerToolsBar.PaneFocusRequested += (_, _) => (ViewerSlot.Child as DicomViewerView)?.FocusActivePane();
    }
}
