using System;
using System.Linq;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>A CBT exercise's Start Exercise (CBT-10): Sim Med opens on Prepare with the exercise's scenario chosen.</summary>
public sealed partial class SimMedViewModel
{
    /// <summary>
    /// Shows Prepare with the scenario named <paramref name="name"/> chosen (a built-in or a saved one; the first by that name). A live
    /// run, an open scenario editor or a scenario that is not on this computer keep the selection and say so in Prepare.
    /// </summary>
    public void ShowScenario(string name)
    {
        Workspace = SimMedWorkspace.Prepare;
        if (RunStage == SimMedRunStage.Running)
        {
            PrepareMessage = $"A run is live. End it, then choose \"{name}\" to start the exercise.";
            return;
        }
        if (PrepareMode == PrepareMode.Editor)
        {
            PrepareMessage = $"Save or cancel the scenario you are editing, then choose \"{name}\".";
            return;
        }
        PrepareMode = PrepareMode.Viewer;
        if (ScenarioItems.FirstOrDefault(i => string.Equals(i.Scenario.Name, name, StringComparison.OrdinalIgnoreCase)) is { } item)
        {
            SelectedScenarioItem = item;
            PrepareMessage = string.Empty;
        }
        else PrepareMessage = $"The scenario \"{name}\" is not on this computer yet. It comes down with the next sync.";
    }
}
