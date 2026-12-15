using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.ViewModels.Planning;

namespace Olympus_2.ViewModels.Boards;

/// <summary>Booking on Boards: the warnings before a day is booked (Q14, Q35), the shaded days, Reschedule Day (Q15), cover (Q16) and Directions (Q66).</summary>
public partial class BoardsViewModel
{
    /// <summary>Directions… on a card with a site.</summary>
    [RelayCommand]
    private void CardDirections(BoardCardViewModel? card)
    {
        if (card?.Tag is not CalendarTask { WorkSiteId: { } siteId }) return;
        Sites? site = null;
        if (Try("Directions", () => site = EquipmentManager.GetSite(siteId), failure: "Could not read the site.")) DirectionsViewModel.Show(Dialog, site);
    }
}
