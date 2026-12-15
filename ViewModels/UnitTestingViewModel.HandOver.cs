using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels.Planning;

namespace Olympus_2.ViewModels;

/// <summary>Hand Over… on a draft in the unit's test list (Q69): the draft moves to a colleague's open drafts.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>The selected test is a draft that this account may hand over (its own, or any for an administrator).</summary>
    public bool CanHandOver => HandOverProblem() is null;

    /// <summary>Why the selected test can't be handed over, or null. A check that could not be made counts as a reason.</summary>
    private string? HandOverProblem()
    {
        string? problem = null;
        return Attempt(() => problem = DraftHandover.Problem(SelectedSession, GlobalConfig.currentUser), "Could not check this draft.") ?? problem;
    }

    /// <summary>The menu item's tooltip: what it does, or why it is off.</summary>
    public string HandOverTip => SelectedSession is null ? "Select a draft first"
        : HandOverProblem() ?? "Move this draft to a colleague's open drafts, with a note";

    [RelayCommand]
    private void HandOverDraft()
    {
        if (!CanHandOver || SelectedSession is not { Id: { } id } session || GlobalConfig.currentUser is not { } actor) return;
        HandOverDraftViewModel? dialog = null;
        if (!Try("Hand Over Draft", () => dialog = new HandOverDraftViewModel(_dialog, id, $"{session.TestType} of {session.TestDateDisplay}",
                session.Physicist, CalendarTaskRepository.GetUsers(), actor), failure: "Could not read the staff list.") || dialog is null) return;
        HandOverDraftViewModel.Show(_dialog, dialog, handed =>
        {
            Refresh();
            UndoOffers.Offer(new ReversibleAction($"Draft handed over to {handed.To}", () =>
            {
                Try("Hand Over Draft", () => DraftHandover.TakeBack(handed, actor), failure: "Could not take the draft back.");
                Refresh();
            }));
        });
    }
}
