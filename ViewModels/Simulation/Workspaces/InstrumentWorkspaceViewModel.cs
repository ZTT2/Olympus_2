using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>The Instrument console: a scanner-console arrangement (its layout arrives in Phase 6B; until then the viewer and a placeholder).</summary>
public sealed class InstrumentWorkspaceViewModel(StudyScreenViewModel study) : WorkspaceViewModel(study)
{
    public override SimulationLayout Layout => SimulationLayout.Instrument;
}
