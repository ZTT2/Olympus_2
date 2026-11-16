using System;
using Avalonia.Controls;
using Olympus_2.Views;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The hosted viewer's ribbon tabs, Measurements toggle and tool-row toggle in a workspace's own layout (see the markup); its
/// <c>DataContext</c> is the study screen's <see cref="ViewModels.DicomViewerViewModel"/>.
/// </summary>
public partial class HostedViewerToolbar : UserControl
{
    public HostedViewerToolbar()
    {
        InitializeComponent();
        ViewerTools.PaneFocusRequested += (_, _) => PaneFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A tool or a preset was chosen: the workspace gives the viewer's active pane the focus (as the viewer's own ribbon does).</summary>
    public event EventHandler? PaneFocusRequested;

    /// <summary>The ribbon tabs (Home, Layout, Image) shown here.</summary>
    internal ViewerRibbonTabs Tools => ViewerTools;
}
