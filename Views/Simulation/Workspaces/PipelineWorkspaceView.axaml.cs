using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Simulation.Workspaces;

namespace Olympus_2.Views.Simulation.Workspaces;

/// <summary>
/// The Pipeline canvas workspace of the study screen (see <see cref="PipelineWorkspaceViewModel"/>); arrangement only. Wiring: the
/// wrapper follows the study only while this view is on screen (so a workspace switched away is not kept alive); Enter or a
/// double-click on a node shows the inspector and moves the focus into it; the drawer's row gives its height back under Focus Image
/// and comes back at the height it was dragged to.
/// </summary>
public partial class PipelineWorkspaceView : UserControl
{
    /// <summary>The drawer's row of the image column (image, splitter, drawer); the drawer sits under the image only.</summary>
    internal const int DrawerRowIndex = 2;

    private PipelineWorkspaceViewModel? _vm;
    private GridLength _drawerHeight;

    public PipelineWorkspaceView()
    {
        InitializeComponent();
        _drawerHeight = ImageAndDrawer.RowDefinitions[DrawerRowIndex].Height;
        Drawer.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) SizeDrawerRow();
        };
        StageGraph.NodeActivated += (_, _) => ShowInspector();
        ViewerToolsBar.PaneFocusRequested += (_, _) => (ViewerSlot.Child as DicomViewerView)?.FocusActivePane();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(DataContext as PipelineWorkspaceViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Watch(this.IsAttachedToVisualTree() ? DataContext as PipelineWorkspaceViewModel : null);
    }

    private void Watch(PipelineWorkspaceViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        _vm?.Deactivate();
        _vm = vm;
        _vm?.Activate();
    }

    /// <summary>Enter or a double-click on a node: the inspector shows (leaving Focus Image) and its first control takes the focus.</summary>
    internal void ShowInspector()
    {
        if (_vm is null) return;
        _vm.IsInspectorOpen = true;
        _vm.Study.IsFocusImage = false;
        Dispatcher.UIThread.Post(() => Inspector.FocusFirst(), DispatcherPriority.Background);
    }

    private void SizeDrawerRow()
    {
        var row = ImageAndDrawer.RowDefinitions[DrawerRowIndex];
        if (Drawer.IsVisible)
        {
            row.Height = _drawerHeight;
            return;
        }
        _drawerHeight = row.Height;
        row.Height = GridLength.Auto;
    }
}
