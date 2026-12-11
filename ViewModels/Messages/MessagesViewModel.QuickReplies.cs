using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Messages;

namespace Olympus_2.ViewModels.Messages;

/// <summary>Manage quick replies (option 6, staff): the practice's saved texts with {site}, {unit} and {date}.</summary>
public sealed partial class MessagesViewModel
{
    [ObservableProperty] private bool _isManagingReplies;

    /// <summary>The saved quick replies being managed (the built-in ones have ID 0 and are replaced by the first save).</summary>
    [ObservableProperty] private IReadOnlyList<QuickReply> _managedReplies = [];

    [ObservableProperty] private QuickReply? _editedReply;
    [ObservableProperty] private string _replyName = string.Empty;
    [ObservableProperty] private string _replyBody = string.Empty;

    partial void OnEditedReplyChanged(QuickReply? value)
    {
        ReplyName = value?.Name ?? string.Empty;
        ReplyBody = value?.Body ?? string.Empty;
    }

    [RelayCommand]
    private void ManageReplies()
    {
        if (!IsStaff) return;
        ManagedReplies = Models.Messages.QuickReplies.All();
        EditedReply = null;
        IsManagingReplies = true;
    }

    [RelayCommand]
    private void CloseReplies()
    {
        IsManagingReplies = false;
        _quickReplies = null;
        OnPropertyChanged(nameof(QuickReplies));
        OnPropertyChanged(nameof(HasQuickReplies));
    }

    [RelayCommand]
    private void NewReply() => EditedReply = null;

    [RelayCommand]
    private void SaveReply()
    {
        int? id = EditedReply is { Id: > 0 } saved ? saved.Id : null;
        if (!Try("Quick reply", () => Models.Messages.QuickReplies.Save(id, ReplyName, ReplyBody, _now()), "Saved.")) return;
        ManagedReplies = Models.Messages.QuickReplies.All();
        EditedReply = null;
    }

    [RelayCommand]
    private void RemoveReply(QuickReply? reply)
    {
        if (reply is not { Id: > 0 }) return;
        if (!Try("Quick reply", () => Models.Messages.QuickReplies.Remove(reply.Id), "Removed.")) return;
        ManagedReplies = Models.Messages.QuickReplies.All();
        EditedReply = null;
    }
}
