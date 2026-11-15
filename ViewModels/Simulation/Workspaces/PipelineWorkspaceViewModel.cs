using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>The Pipeline canvas: the acquisition as a graph of stages (its layout arrives in Phase 6B; until then the viewer and a placeholder).</summary>
public sealed class PipelineWorkspaceViewModel(StudyScreenViewModel study) : WorkspaceViewModel(study)
{
    public override SimulationLayout Layout => SimulationLayout.Pipeline;
}
