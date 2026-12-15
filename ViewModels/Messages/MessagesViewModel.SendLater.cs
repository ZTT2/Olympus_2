using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Messages;

/// <summary>Send later (Q34): queue the typed message for a time, and the Scheduled list.</summary>
public sealed partial class MessagesViewModel
{
    /// <summary>Send Later is offered to staff, on a conversation that exists, with something typed (a staff note is not sent).</summary>
    /// <summary>The page's dialogs (Send Later, Scheduled).</summary>
    public ShadUI.DialogManager Dialog { get; } = new();

    /// <summary>Staff accounts see the Send Later and Scheduled buttons.</summary>
    public bool IsStaffUser => IsStaff;

    public bool CanSendLater => IsStaff && Selected?.Entry.Conversation is not null && !WritesStaffNote && !string.IsNullOrWhiteSpace(DraftText);

    [RelayCommand(CanExecute = nameof(CanSendLater))]
    private void SendLater()
    {
        if (Selected?.Entry.Conversation is not { } conversation) return;
        var problem = SendLaterViewModel.Open(Dialog, conversation.Id, SelectedTitle, DraftText, () =>
        {
            DraftText = string.Empty;
            PendingFiles.Clear();
            SelectedCard = null;
            NotifyUser("Send later", "Queued. See it under Scheduled.");
        });
        if (problem is not null) NotifyUser("Send later", problem, success: false);
    }

    [RelayCommand]
    private void ShowScheduled() => ScheduledSendsViewModel.Open(Dialog);

}
