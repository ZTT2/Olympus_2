using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels.Planning;

namespace Olympus_2.ViewModels;

/// <summary>Two small actions on the Dashboard's cards: Directions… on a planned visit (Q66) and Hand Over… on an open draft (Q69).</summary>
public partial class DashboardViewModel
{
    [RelayCommand]
    private void VisitDirections(UpcomingVisit? visit)
    {
        visit ??= NextVisit?.Visit;
        if (visit is null) return;
        Sites? site = null;
        if (Try("Directions", () => site = EquipmentManager.GetSite(visit.SiteId), failure: "Could not read the site.")) DirectionsViewModel.Show(Dialog, site);
    }

    [RelayCommand]
    private void HandOverDraft(DraftRow? row)
    {
        if (row is null) return;
        var actor = CurrentUser;
        HandOverDraftViewModel? dialog = null;
        if (!Try("Hand Over Draft", () =>
            {
                if (DraftHandover.IsTraineesDraft(row.Draft.SessionId)) throw new System.InvalidOperationException(DraftHandover.TraineeDraft);
                dialog = new HandOverDraftViewModel(Dialog, row.Draft.SessionId, $"{row.Draft.UnitLabel} · {row.Draft.Detail}", actor.DisplayName,
                    CalendarTaskRepository.GetUsers(), actor);
            }, failure: "Could not read the staff list.") || dialog is null) return;
        HandOverDraftViewModel.Show(Dialog, dialog, handed =>
        {
            LoadMyOpenDrafts();
            UndoOffers.Offer(new ReversibleAction($"Draft handed over to {handed.To}", () =>
            {
                Try("Hand Over Draft", () => DraftHandover.TakeBack(handed, actor), failure: "Could not take the draft back.");
                LoadMyOpenDrafts();
            }));
        });
    }
}
