using System;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// A planned visit's Confirm and Ask to Move on the Visits tab (BRD.17): a client account tells the practice the visit suits the
/// site, or asks to move it with the days that suit better (<see cref="VisitMoveDialogViewModel"/>). Staff see the same buttons
/// disabled in a preview. The answer shows on the row; the practice sees it on the Boards card and in Messages.
/// </summary>
public sealed partial class ClientDashboardViewModel
{
    public string ConfirmVisitTip => CanRespond ? "Tell your medical physicist the visit suits you" : PreviewOnly;
    public string AskToMoveVisitTip => CanRespond ? "Ask your medical physicist for another day" : PreviewOnly;

    /// <summary>Confirm a planned visit: one answer for each task of the visit day.</summary>
    [RelayCommand]
    private void ConfirmVisit(PlannedVisit? visit)
    {
        if ((visit ?? SelectedVisit) is not { TaskIds.Count: > 0 } v || !CanRespond) return;
        if (Try("Visits", () => VisitAnswers.Answer(v.TaskIds!, ClientWrites.VisitConfirmed, null, null, null, DateTime.Now),
                "Your medical physicist sees that you confirmed the visit.", "Could not confirm the visit."))
            Refresh();
    }

    /// <summary>Ask to move a planned visit: the dialog takes the preferred days and a note.</summary>
    [RelayCommand]
    private void AskToMoveVisit(PlannedVisit? visit)
    {
        if ((visit ?? SelectedVisit) is not { TaskIds.Count: > 0 } v || !CanRespond) return;
        Dialog.CreateDialog(new VisitMoveDialogViewModel(Dialog, v))
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Visits", "Your medical physicist sees that you asked to move the visit.");
                Refresh();
            })
            .Dismissible()
            .Show();
    }
}
