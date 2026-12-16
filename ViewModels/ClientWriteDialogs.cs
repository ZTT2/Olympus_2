using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// A note given with a decision (Decline a client request, Reject a technologist's QC record; D305): the note is required and
/// <paramref name="apply"/> does the write, returning a problem to show or null.
/// </summary>
public partial class DecisionNoteViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string> _apply;
    private readonly string _failure;

    public DecisionNoteViewModel(DialogManager dialog, string title, string lead, string summary, string primaryText, string failure,
        Action<string> apply)
    {
        _dialog = dialog;
        _apply = apply;
        _failure = failure;
        Title = title;
        Lead = lead;
        Summary = summary;
        PrimaryText = primaryText;
    }

    public string Title { get; }
    public string Lead { get; }
    public string Summary { get; }
    public string PrimaryText { get; }

    /// <summary>The note box's label; a note that may stay empty has no *.</summary>
    public string NoteLabel { get; init; } = "Note *";
    public bool NeedsNote { get; init; } = true;
    public string NoteMissing { get; init; } = "Enter a note.";

    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _noteError;
    [ObservableProperty] private string? _validationMessage;

    partial void OnNoteChanged(string? value) => NoteError = null;

    [RelayCommand]
    private void Confirm()
    {
        ValidationMessage = NoteError = null;
        if (NeedsNote && string.IsNullOrWhiteSpace(Note))
        {
            ValidationMessage = NoteError = NoteMissing;
            return;
        }

        if (Attempt(() => _apply(Note?.Trim() ?? string.Empty), _failure) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
