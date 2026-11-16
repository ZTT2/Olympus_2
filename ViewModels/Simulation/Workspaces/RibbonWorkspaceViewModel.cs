using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>The Ribbon console (the default): the DICOM Viewer's paradigm, the study browser left, the viewer centre and the side panel right.</summary>
public sealed class RibbonWorkspaceViewModel(StudyScreenViewModel study) : WorkspaceViewModel(study)
{
    public override SimulationLayout Layout => SimulationLayout.Ribbon;

    /// <summary>The View tab holds the viewer's ribbon tabs, open (plan decision P10).</summary>
    public override bool HostsViewerRibbon => true;
}
