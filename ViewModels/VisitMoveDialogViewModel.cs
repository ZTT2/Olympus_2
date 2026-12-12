using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Ask to Move a planned visit (BRD.17), from the Client Dashboard's Visits tab: the days that suit the site better and a note.
/// The answer goes to every task of the visit day (<see cref="VisitAnswers.Answer"/>); the practice sees it on the Boards card
/// and in Messages.
/// </summary>
public sealed partial class VisitMoveDialogViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Func<DateTime> _now;

    public VisitMoveDialogViewModel(DialogManager dialog, PlannedVisit visit, Func<DateTime>? now = null)
    {
        _dialog = dialog;
        Visit = visit ?? throw new ArgumentNullException(nameof(visit));
        _now = now ?? (() => DateTime.Now);
    }

    public PlannedVisit Visit { get; }

    /// <summary>"North Clinic · Tuesday, December 15, 2026 · Whole site".</summary>
    public string Subtitle => $"{Visit.SiteName} · {Visit.DateText} · {Visit.UnitsText}";

    [ObservableProperty] private DateTime? _preferredFrom;
    [ObservableProperty] private DateTime? _preferredTo;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Send()
    {
        ValidationMessage = null;
        if (PreferredFrom is null && PreferredTo is null && string.IsNullOrWhiteSpace(Note))
        {
            ValidationMessage = "Give the days that suit you better, or a note.";
            return;
        }
        if (Attempt(() => VisitAnswers.Answer(Visit.TaskIds ?? [], ClientWrites.VisitMoveAsked, PreferredFrom, PreferredTo, Note, _now()),
                "Could not send your answer.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
