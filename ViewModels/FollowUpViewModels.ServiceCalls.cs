using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

// The corrective action loop on the Follow-ups page: the service call that fixes the selected follow-up, its events in the
// history, and Log Service Call (the service call editor with the follow-up ticked).
public partial class FollowUpsViewModel
{
    /// <summary>The page's dialogs (the service call editor and the Book retest offer).</summary>
    public DialogManager Dialog { get; } = CreateDialogManager();

    private static DialogManager CreateDialogManager()
    {
        var dialog = new DialogManager();
        dialog.Register<ServiceCallEditorView, ServiceCallEditorViewModel>();
        return dialog;
    }

    /// <summary>The linked service calls of the follow-ups, by call ID (one read for every follow-up).</summary>
    private static Dictionary<int, ServiceCall> LinkedServiceCalls(IEnumerable<Models.Testing.TestIssue> issues) =>
        ServiceCalls.GetByIds(issues.Where(i => i.ServiceCallId is not null).Select(i => i.ServiceCallId!.Value));

    /// <summary>The selected follow-up is open, its unit exists and no service call fixes it yet: Log Service Call is offered.</summary>
    public bool CanLogServiceCall => CanChange && Selected is { ServiceCall: null, Unit.id: not null };

    /// <summary>The service call history lines of a follow-up: logged, then closed.</summary>
    private static IEnumerable<FollowUpHistoryEntry> ServiceCallHistory(IssueRow row)
    {
        if (row.ServiceCall is not { } call) yield break;
        yield return new(call.OpenedDisplay, $"Service call logged: {call.Vendor}", FollowUpHistoryEntry.Service);
        if (!call.IsOpen) yield return new(call.ClosedDisplay, $"Service call closed: {call.Vendor}", FollowUpHistoryEntry.Service);
    }

    /// <summary>
    /// *Log Service Call*: opens the service call editor for the follow-up's unit with this follow-up ticked under "Follow-ups
    /// this call fixes". A call saved closed offers Book retest.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanLogServiceCall))]
    private void LogServiceCall()
    {
        if (!CanLogServiceCall || Selected is not { Unit: { } unit } row) return;
        var editor = new ServiceCallEditorViewModel(Dialog, unit, null, row.Issue.Id);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Service Log", "Service call added");
                Reload(keepEdits: true);
                if (editor.OfferRetest) RetestOffer.Show(Dialog, unit, () => BookRetest(unit, editor.SavedCall));
            })
            .Show();
    }

    /// <summary>*Book Retest*: the unit's retest on the calendar today; the unit's work state then shows Scheduled.</summary>
    private void BookRetest(Units unit, ServiceCall? call)
    {
        int? taskId = null;
        if (Try("Calendar", () => taskId = RetestOffer.BookToday(unit, call), failure: RetestOffer.Failure))
            NotifyUser("Calendar", RetestOffer.Booked(taskId), taskId is not null);
    }
}
