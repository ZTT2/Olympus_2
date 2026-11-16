using Avalonia.Controls;

namespace Olympus_2.Views.Simulation.Workspaces;

/// <summary>
/// The Ribbon console workspace of the study screen (see <see cref="ViewModels.Simulation.Workspaces.RibbonWorkspaceViewModel"/>);
/// arrangement only: the side panel's resizable column takes its widths from the theme's tokens, and a tool chosen in the View tab's
/// viewer ribbon gives the viewer's active pane the focus, as it does in the viewer's own ribbon.
/// </summary>
public partial class RibbonWorkspaceView : UserControl
{
    /// <summary>The token of the side panel's starting width (dp).</summary>
    public const string SidePanelWidthKey = "SidePanelWidth";

    /// <summary>The token of the side panel's narrowest width: its four tabs and the Set-up toggles still fit (dp).</summary>
    public const string SidePanelMinWidthKey = "DialogWidthSm";

    public RibbonWorkspaceView()
    {
        InitializeComponent();
        // The tokens live in the application's theme (Styles/Theme.axaml); the view is not in the tree yet.
        var app = Avalonia.Application.Current;
        if (app?.TryGetResource(SidePanelWidthKey, app.ActualThemeVariant, out var width) == true && width is double w) _sidePanelWidth = new GridLength(w);
        if (app?.TryGetResource(SidePanelMinWidthKey, app.ActualThemeVariant, out var min) == true && min is double m) _sidePanelMinWidth = m;
        // Under Focus Image the side panel hides and its column gives its width back; it comes back at the width it was dragged to.
        SidePanelColumn.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) SizeSidePanelColumn();
        };
        SizeSidePanelColumn();
        ViewerTools.PaneFocusRequested += (_, _) => (ViewerSlot.Child as DicomViewerView)?.FocusActivePane();
    }

    private GridLength _sidePanelWidth = GridLength.Auto;
    private double _sidePanelMinWidth;

    private void SizeSidePanelColumn()
    {
        var column = WorkspaceBody.ColumnDefinitions[SidePanelColumnIndex];
        if (SidePanelColumn.IsVisible)
        {
            column.MinWidth = _sidePanelMinWidth;
            column.Width = _sidePanelWidth;
            return;
        }
        if (column.Width.IsAbsolute) _sidePanelWidth = column.Width;
        column.MinWidth = 0;
        column.Width = GridLength.Auto;
    }

    /// <summary>The side panel's column of the workspace body (browser, centre, splitter, side panel).</summary>
    internal const int SidePanelColumnIndex = 3;
}
