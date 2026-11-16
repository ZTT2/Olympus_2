using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>
/// The Teaching notebook (step 6.12e): the study as a scrolling document of numbered cells (Phantom, Acquisition, Result,
/// Reconstructions, Ground truth, Details, Notes) bound to the same study, with an outline in the margin. Its only state is which
/// edit tray of the Acquisition cell is open (the Kernel tray holds the full KernelPicker, the Physics tray the physics hints); every
/// value lives on <see cref="WorkspaceViewModel.Study"/>.
/// </summary>
public sealed partial class NotebookWorkspaceViewModel(StudyScreenViewModel study) : WorkspaceViewModel(study)
{
    /// <summary>The edit tray with the Default reconstruction's full KernelPicker.</summary>
    public const string KernelTray = "Kernel";

    /// <summary>The edit tray with Set-up's Physics section (each toggle's hint and the approximate-model notes).</summary>
    public const string PhysicsTray = "Physics";

    public override SimulationLayout Layout => SimulationLayout.Notebook;

    /// <summary>The viewer's ribbon tabs sit in the Result cell's toolbar, the row of tool groups hidden at first.</summary>
    public override bool HostsViewerRibbon => true;

    /// <inheritdoc />
    public override bool StartsViewerRibbonMinimised => true;

    /// <summary>The §7 Notes cell edits the study's notes, so the header's Notes box is hidden here (T6).</summary>
    public override bool ShowsHeaderNotes => false;

    /// <summary>The edit tray open under the Acquisition cell's sentences (one at a time), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsKernelTrayOpen), nameof(IsPhysicsTrayOpen))]
    private string? _openTray;

    /// <summary>The Kernel tray (the kernel token's named button opens it: one click to every kernel field).</summary>
    public bool IsKernelTrayOpen
    {
        get => OpenTray == KernelTray;
        set => SetTray(KernelTray, value);
    }

    /// <summary>The Physics tray.</summary>
    public bool IsPhysicsTrayOpen
    {
        get => OpenTray == PhysicsTray;
        set => SetTray(PhysicsTray, value);
    }

    private void SetTray(string tray, bool open)
    {
        if (open) OpenTray = tray;
        else if (OpenTray == tray) OpenTray = null;
    }
}
