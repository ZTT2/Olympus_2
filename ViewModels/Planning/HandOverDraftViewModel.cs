using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Views.Planning;
using ShadUI;

namespace Olympus_2.ViewModels.Planning;

/// <summary>Hand Over Draft (Q69): the colleague and a note. Hand Over moves the draft to their open drafts (<see cref="DraftHandover"/>).</summary>
public sealed partial class HandOverDraftViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly int _sessionId;
    private readonly User _actor;

    public HandOverDraftViewModel(DialogManager? dialog, int sessionId, string testLabel, string? holder, IReadOnlyList<User> staff, User actor)
    {
        _dialog = dialog;
        _sessionId = sessionId;
        _actor = actor;
        Lead = $"{testLabel}. The draft moves to your colleague's open drafts. The readings stay as they are.";
        People = staff.Where(u => !string.Equals(u.DisplayName, holder?.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        _person = People.Count == 1 ? People[0] : null;
    }

    public string Lead { get; }
    public IReadOnlyList<User> People { get; }
    public bool HasNoPeople => People.Count == 0;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(HandOverCommand))] private User? _person;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _errorMessage;

    /// <summary>Set after Hand Over: what Undo gives back.</summary>
    public HandedOverDraft? Result { get; private set; }

    private bool CanHandOver() => Person is not null;

    [RelayCommand(CanExecute = nameof(CanHandOver))]
    private void HandOver()
    {
        if (Person?.UserId is not { } to) return;
        ErrorMessage = Attempt(() => Result = DraftHandover.HandOver(_sessionId, to, Note, _actor), "Could not hand the draft over.");
        if (ErrorMessage is null) _dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog?.Close(this);

    /// <summary>Opens the dialog over a page; <paramref name="done"/> runs after the draft was handed over.</summary>
    public static void Show(DialogManager dialog, HandOverDraftViewModel viewModel, Action<HandedOverDraft> done)
    {
        UnitTabDialogs.Ensure<HandOverDraftView, HandOverDraftViewModel>(dialog);
        dialog.CreateDialog(viewModel).Dismissible().WithSuccessCallback(vm =>
        {
            if (vm.Result is { } handed) done(handed);
        }).Show();
    }
}
