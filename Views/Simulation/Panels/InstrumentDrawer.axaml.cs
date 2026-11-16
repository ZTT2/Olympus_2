using Avalonia.Controls;
using Avalonia.Data.Converters;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The Instrument console's drawer: Ground truth and Details in the console column's place while the study's side-panel tab
/// (<see cref="StudyScreenViewModel.SelectedSidePanelTab"/>) is one of them. The converters read that tab; the drawer holds no state.
/// </summary>
public partial class InstrumentDrawer : UserControl
{
    /// <summary>The Details side-panel tab (0 Set-up, 1 Reconstructions, 2 Ground truth, 3 Details: <c>ShowSidePanelTabCommand</c>).</summary>
    public const int DetailsTab = 3;

    public InstrumentDrawer() => InitializeComponent();

    /// <summary>True when the drawer is open: the tab is Ground truth or Details.</summary>
    public static bool IsOpenFor(int tab) => tab is StudyScreenViewModel.GroundTruthTab or DetailsTab;

    public static FuncValueConverter<int, bool> IsOpen { get; } = new(IsOpenFor);

    /// <summary>The console shows while the drawer is closed.</summary>
    public static FuncValueConverter<int, bool> IsClosed { get; } = new(tab => !IsOpenFor(tab));

    public static FuncValueConverter<int, bool> IsGroundTruth { get; } = new(tab => tab == StudyScreenViewModel.GroundTruthTab);

    public static FuncValueConverter<int, bool> IsDetails { get; } = new(tab => tab == DetailsTab);
}
