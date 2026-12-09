using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.ViewModels.Tour;

namespace Olympus_2.ViewModels;

/// <summary>Settings › About Olympus › Take the Tour Again (accounts that have a tour: not trainees).</summary>
public partial class SettingsViewModel
{
    /// <summary>Starts the first-run tour; set by the shell when it opens this page.</summary>
    public Action? StartTour { get; set; }

    public bool CanTakeTour => TourViewModel.IsAvailableFor(GlobalConfig.currentUser);

    [RelayCommand]
    private void TakeTourAgain()
    {
        if (CanTakeTour) StartTour?.Invoke();
    }
}
