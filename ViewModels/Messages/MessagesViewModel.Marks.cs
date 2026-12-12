using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Messages;

namespace Olympus_2.ViewModels.Messages;

/// <summary>
/// The account's own marks on the rows (on this computer, never synced): a draft kept per row (MSG.08), Mark Unread and Flag
/// (MSG.12), and Mute (MSG.13: no bell for the row's messages until a new request or follow-up step appears).
/// </summary>
public sealed partial class MessagesViewModel
{
    private MessageMarks _marks = new();

    /// <summary>The row whose draft is in the message box now.</summary>
    private string? _draftKey;

    /// <summary>Keeps the message box's text as the draft of the row it was typed in (MSG.08).</summary>
    private void SaveDraft()
    {
        if (_draftKey is null) return;
        if (!_marks.SetDraft(_draftKey, DraftText)) return;
        StoreMarks();
        var hasDraft = _marks.DraftOf(_draftKey) is not null;
        foreach (var row in Rows.Where(r => r.Key == _draftKey)) row.HasDraft = hasDraft;
    }

    /// <summary>Puts the row's kept draft in the message box (empty when it has none).</summary>
    private void RestoreDraft(string? key)
    {
        _draftKey = key;
        DraftText = key is null ? string.Empty : _marks.DraftOf(key) ?? string.Empty;
    }

    private void StoreMarks()
    {
        if (GlobalConfig.currentUser?.UserId is { } me) _markStore.Save(me, _marks);
    }

    /// <summary>Clears the account's unread mark of the row it opens.</summary>
    private void ClearUnreadMark(ConversationRow row)
    {
        if (_marks.SetMarkedUnread(row.Key, false)) StoreMarks();
    }

    public bool IsSelectedFlagged => Selected?.IsFlagged == true;
    public bool IsSelectedMuted => Selected?.IsMuted == true;
    public string FlagText => IsSelectedFlagged ? "Unflag" : "Flag";
    public string MuteText => IsSelectedMuted ? "Unmute" : "Mute";

    /// <summary>Mark Unread: the row shows as unread again (in the list and the Unread filter) until it is opened again; the list's selection is cleared.</summary>
    [RelayCommand]
    private void MarkUnread(ConversationRow? row)
    {
        row ??= Selected;
        if (row is null) return;
        if (_marks.SetMarkedUnread(row.Key, true)) StoreMarks();
        if (Selected?.Key == row.Key) Selected = null;
        Reload();
    }

    /// <summary>Flag / Unflag: keeps the row in the Flagged filter.</summary>
    [RelayCommand]
    private void ToggleFlag(ConversationRow? row)
    {
        row ??= Selected;
        if (row is null) return;
        if (_marks.SetFlagged(row.Key, !row.IsFlagged)) StoreMarks();
        Reload();
    }

    /// <summary>Mute / Unmute: a muted row stays in the list but its messages stop ringing the bell.</summary>
    [RelayCommand]
    private void ToggleMute(ConversationRow? row)
    {
        row ??= Selected;
        if (row is null) return;
        if (_marks.SetMuted(row.Key, !row.IsMuted, _now())) StoreMarks();
        NotifyUser(row.IsMuted ? "Unmuted" : "Muted", row.IsMuted ? "Its messages ring the bell again."
            : "Its messages no longer ring the bell, until a new request or follow-up step appears.");
        Reload();
    }

    private void NotifyMarks()
    {
        OnPropertyChanged(nameof(IsSelectedFlagged));
        OnPropertyChanged(nameof(IsSelectedMuted));
        OnPropertyChanged(nameof(FlagText));
        OnPropertyChanged(nameof(MuteText));
    }
}
