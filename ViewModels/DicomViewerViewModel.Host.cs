using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

// A host that carries the viewer's ribbon tabs itself (the Simulation Ribbon console's View tab, plan decision P10).
public sealed partial class DicomViewerViewModel
{
    /// <summary>
    /// The host shows the ribbon tabs (<see cref="Views.ViewerRibbonTabs"/>) in its own ribbon, so the viewer hides its ribbon row; its
    /// side panel then follows <see cref="IsSidePanelOpen"/> (the host's toggle). Set at run time: a host may switch arrangements.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRibbon), nameof(ShowsSidePanel))]
    private bool _isRibbonHostedOutside;

    /// <summary>The side panel is open while the ribbon is hosted outside (it starts closed there, so the image keeps its space).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSidePanel))]
    private bool _isSidePanelOpen;

    /// <summary>What every empty pane says (the drag hint on the DICOM Viewer page; a host sets its own, e.g. a Draft study's).</summary>
    [ObservableProperty] private string _emptyPaneText = ViewerPaneViewModel.DefaultEmptyText;

    partial void OnEmptyPaneTextChanged(string value)
    {
        foreach (var pane in Panes) pane.EmptyText = value;
    }
}
