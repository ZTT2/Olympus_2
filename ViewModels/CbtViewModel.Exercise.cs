using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels;

/// <summary>
/// A CBT exercise's one action, Start Exercise (CBT-10): the Sim Rad page with the linked study on screen, or Sim Med on Prepare with
/// the linked scenario chosen. The shell does the page change (<see cref="SimulationNavigator"/>, <see cref="SimMedNavigator"/>); a
/// study that is not on this computer says so there.
/// </summary>
public sealed partial class CbtViewModel
{
    [RelayCommand]
    private void StartExercise(Control? anchor)
    {
        if (ItemOf(anchor) is { IsExercise: true } item) StartExerciseOf(item);
    }

    private void StartExerciseOf(CbtItemViewModel item)
    {
        switch (CbtExercise.Parse(item.Url))
        {
            case { Target: CbtExerciseTarget.SimRad } t:
                SimulationNavigator.Open(t.Key);
                break;
            case { Target: CbtExerciseTarget.SimMed } t:
                SimMedNavigator.OpenScenario(t.Key);
                break;
            default:
                NotifyUser("CBT", "This exercise has no study or scenario linked. Edit it to choose one.", success: false);
                break;
        }
    }
}
