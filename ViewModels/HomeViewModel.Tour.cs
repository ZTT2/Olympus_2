using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.ViewModels.Tour;

namespace Olympus_2.ViewModels;

/// <summary>The first-run tour: offered at sign-in (<see cref="ShowStartPage"/>), started again from Settings.</summary>
public partial class HomeViewModel
{
    private TourViewModel? _tour;

    /// <summary>The tour's offer and callouts, drawn by <c>TourLayerView</c> over the shell. Its steps open pages through <see cref="GoToPage"/>.</summary>
    public TourViewModel Tour => _tour ??= new TourViewModel(TourStateStore.Default, GoToPage);

    /// <summary>Settings › Take the Tour Again.</summary>
    public void StartTour() => Tour.Start(GlobalConfig.currentUser);
}
