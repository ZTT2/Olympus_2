using System;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>
/// A workspace of the study screen (plan §3.0): a thin wrapper around the study screen's view model, one class per
/// arrangement so the type-name <c>ViewLocator</c> picks its view (an enum alone would not switch views). It exposes only
/// <see cref="Study"/> and its own presentation flags; every state and command stays on <see cref="StudyScreenViewModel"/>,
/// so switching keeps the selection, slice, window/level, zoom, open panel and a running job.
/// </summary>
public abstract class WorkspaceViewModel : ViewModelBase
{
    protected WorkspaceViewModel(StudyScreenViewModel study)
    {
        ArgumentNullException.ThrowIfNull(study);
        Study = study;
    }

    /// <summary>The study screen this workspace arranges.</summary>
    public StudyScreenViewModel Study { get; }

    /// <summary>Which workspace this is (what <c>UserSimulationSettings.Layout</c> stores).</summary>
    public abstract SimulationLayout Layout { get; }

    /// <summary>The workspace's name, as the Workspace menu shows it.</summary>
    public string Label => SimulationLayouts.LabelOf(Layout);

    /// <summary>The wrapper of <paramref name="layout"/> for <paramref name="study"/>.</summary>
    public static WorkspaceViewModel For(SimulationLayout layout, StudyScreenViewModel study) => layout switch
    {
        SimulationLayout.Pipeline => new PipelineWorkspaceViewModel(study),
        SimulationLayout.Instrument => new InstrumentWorkspaceViewModel(study),
        SimulationLayout.Notebook => new NotebookWorkspaceViewModel(study),
        _ => new RibbonWorkspaceViewModel(study),
    };
}
