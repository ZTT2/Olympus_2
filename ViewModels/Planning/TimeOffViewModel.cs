using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Views.Planning;
using ShadUI;

namespace Olympus_2.ViewModels.Planning;

/// <summary>
/// Time Off and Cover (Q14, Q16): an account's own leave, with a note that only that person and administrators see, and who covers for them
/// between two dates. An administrator can choose a colleague. Cover ends by itself after its last day.
/// </summary>
public sealed partial class TimeOffViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly User _actor;
    private readonly DateTime _today;
    private readonly IReadOnlyList<User> _staff;

    public TimeOffViewModel(DialogManager? dialog, User actor, IReadOnlyList<User> staff, DateTime today)
    {
        _dialog = dialog;
        _actor = actor;
        _today = today.Date;
        _staff = staff;
        People = actor.IsAdministrator ? staff : staff.Where(u => u.UserId == actor.UserId).ToList();
        _person = People.FirstOrDefault(u => u.UserId == actor.UserId) ?? People.FirstOrDefault();
        Load();
    }

    public IReadOnlyList<User> People { get; }
    public bool CanChoosePerson => _actor.IsAdministrator;

    [ObservableProperty] private User? _person;

    partial void OnPersonChanged(User? value)
    {
        CancelEdit();
        BookedText = null;
        Load();
    }

    // ---- time off

    public BulkObservableCollection<TimeOffEntry> Entries { get; } = new();
    public bool HasNoEntries => Entries.Count == 0;

    [ObservableProperty] private DateTime? _from;
    [ObservableProperty] private DateTime? _to;
    [ObservableProperty] private string? _note;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsEditing), nameof(SaveText))] private TimeOffEntry? _editing;
    [ObservableProperty] private string? _errorMessage;

    /// <summary>After a save: the visits and tasks already booked on those days.</summary>
    [ObservableProperty] private string? _bookedText;

    public bool IsEditing => Editing is not null;
    public string SaveText => IsEditing ? "Save Changes" : "Add Time Off";

    /// <summary>The last day follows the first day until the user sets a later one.</summary>
    partial void OnFromChanged(DateTime? value)
    {
        if (value is { } from && (To is null || To < from)) To = from;
    }

    [RelayCommand]
    private void SaveTimeOff()
    {
        BookedText = null;
        if (Person?.UserId is not { } user) return;
        if (TimeOffStore.Problem(From, To, Note) is { } problem)
        {
            ErrorMessage = problem;
            return;
        }

        DateTime from = From!.Value, to = To!.Value;
        ErrorMessage = Attempt(() => TimeOffStore.Save(Editing?.Id ?? 0, user, from, to, Note, _actor), "Could not save the time off.");
        if (ErrorMessage is not null) return;
        Changed = true;
        Attempt(() =>
        {
            var booked = CalendarTaskRepository.GetTasksInRange(from, to, _actor)
                .Count(t => t.AssignedUserId == user && !t.IsCompleted && t.Kind != Models.Boards.TaskKind.Away);
            BookedText = booked == 0 ? null
                : $"{booked.Plural("task is", "tasks are")} already booked on these days. Use Reschedule Day on Boards to move a day.";
        });
        CoverFrom = from;
        CoverTo = to;
        CancelEdit();
        Load();
    }

    [RelayCommand]
    private void Edit(TimeOffEntry? entry)
    {
        if (entry is null) return;
        Editing = entry;
        To = entry.To;
        From = entry.From;
        Note = entry.Note;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        Editing = null;
        From = To = null;
        Note = null;
    }

    [RelayCommand]
    private void Delete(TimeOffEntry? entry)
    {
        if (entry is null) return;
        ErrorMessage = Attempt(() => TimeOffStore.Delete(entry.Id, _actor), "Could not delete the time off.");
        if (ErrorMessage is null) Changed = true;
        if (Editing?.Id == entry.Id) CancelEdit();
        Load();
    }

    // ---- cover

    public BulkObservableCollection<User> CoverChoices { get; } = new();
    public BulkObservableCollection<WorkCoverEntry> Covers { get; } = new();
    public bool HasNoCovers => Covers.Count == 0;

    [ObservableProperty] private User? _coverPerson;
    [ObservableProperty] private DateTime? _coverFrom;
    [ObservableProperty] private DateTime? _coverTo;

    partial void OnCoverFromChanged(DateTime? value)
    {
        if (value is { } from && (CoverTo is null || CoverTo < from)) CoverTo = from;
    }

    [RelayCommand]
    private void AddCover()
    {
        if (Person?.UserId is not { } away) return;
        if (WorkCoverStore.Problem(away, CoverPerson?.UserId, CoverFrom, CoverTo) is { } problem)
        {
            ErrorMessage = problem;
            return;
        }

        ErrorMessage = Attempt(() => WorkCoverStore.Add(away, CoverPerson!.UserId!.Value, CoverFrom!.Value, CoverTo!.Value, _actor), "Could not save the cover.");
        if (ErrorMessage is not null) return;
        Changed = true;
        CoverPerson = null;
        CoverFrom = CoverTo = null;
        Load();
    }

    [RelayCommand]
    private void EndCover(WorkCoverEntry? entry)
    {
        if (entry is null) return;
        ErrorMessage = Attempt(() => WorkCoverStore.Delete(entry.Id, _actor), "Could not end the cover.");
        if (ErrorMessage is null) Changed = true;
        Load();
    }

    // ---- the dialog

    /// <summary>Something was saved: the page reads its days again when the dialog closes.</summary>
    public bool Changed { get; private set; }

    private void Load()
    {
        var user = Person?.UserId;
        var problem = Attempt(() =>
        {
            Entries.ReplaceAll(TimeOffStore.Between(_today, _today.AddYears(2), _actor).Where(e => e.UserId == user).OrderBy(e => e.From).ToList());
            Covers.ReplaceAll(WorkCoverStore.Current(_today).Where(c => c.AwayUserId == user).OrderBy(c => c.From).ToList());
        }, "Could not read the time off.");
        if (problem is not null) ErrorMessage = problem;
        CoverChoices.ReplaceAll(_staff.Where(u => u.UserId != user).ToList());
        OnPropertyChanged(nameof(HasNoEntries));
        OnPropertyChanged(nameof(HasNoCovers));
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = Changed });

    public static void Show(DialogManager dialog, TimeOffViewModel viewModel, Action changed)
    {
        UnitTabDialogs.Ensure<TimeOffView, TimeOffViewModel>(dialog);
        dialog.CreateDialog(viewModel).WithSuccessCallback(_ => changed()).Show();
    }
}
