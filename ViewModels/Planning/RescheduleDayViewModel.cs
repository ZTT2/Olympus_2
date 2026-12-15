using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Services;
using Olympus_2.Views.Planning;
using ShadUI;

namespace Olympus_2.ViewModels.Planning;

/// <summary>A draft message to one affected site, as the user may change it. Olympus never sends it.</summary>
public sealed partial class SiteDraftRow : ObservableObject
{
    private readonly LetterDraft _draft;
    private readonly Func<SiteDraftRow, Control?, Task> _copy, _mail;

    public SiteDraftRow(LetterDraft draft, Func<SiteDraftRow, Control?, Task> copy, Func<SiteDraftRow, Control?, Task> mail)
    {
        _draft = draft;
        _subject = draft.Subject;
        _body = draft.Body;
        _copy = copy;
        _mail = mail;
    }

    public string To => "To: " + _draft.ToLine;
    [ObservableProperty] private string _subject;
    [ObservableProperty] private string _body;
    [ObservableProperty] private string? _state;

    public LetterDraft Current => _draft with { Subject = Subject, Body = Body };

    [RelayCommand]
    private Task Copy(Control? anchor) => _copy(this, anchor);

    [RelayCommand]
    private Task OpenInMail(Control? anchor) => _mail(this, anchor);
}

/// <summary>
/// Reschedule Day (Q15): the person, the day, and a new date or a colleague; a preview of what moves and what clashes; Move moves all of
/// it at once. Then the second step shows one draft message for each affected site. One Undo puts the whole day back.
/// </summary>
public sealed partial class RescheduleDayViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly User _actor;
    private readonly bool _ready;

    public RescheduleDayViewModel(DialogManager? dialog, User actor, IReadOnlyList<User> staff, DateTime day, User? person = null)
    {
        _dialog = dialog;
        _actor = actor;
        Colleagues = staff;
        People = actor.IsAdministrator ? staff : staff.Where(u => u.UserId == actor.UserId).ToList();
        _person = People.FirstOrDefault(u => u.UserId == (person ?? actor).UserId) ?? People.FirstOrDefault();
        _toPerson = Colleagues.FirstOrDefault(u => u.UserId == _person?.UserId);
        _day = day.Date;
        _newDay = NextWorkingDay(day.Date);
        _ready = true;
        Refresh();
    }

    public IReadOnlyList<User> People { get; }
    public IReadOnlyList<User> Colleagues { get; }
    public bool CanChoosePerson => _actor.IsAdministrator;

    [ObservableProperty] private User? _person;
    [ObservableProperty] private DateTime? _day;
    [ObservableProperty] private DateTime? _newDay;
    [ObservableProperty] private User? _toPerson;

    partial void OnPersonChanged(User? oldValue, User? newValue)
    {
        // Keep "the same person" the same person when the first choice changes.
        if (ToPerson is null || ToPerson.UserId == oldValue?.UserId) ToPerson = Colleagues.FirstOrDefault(u => u.UserId == newValue?.UserId);
        Refresh();
    }

    partial void OnDayChanged(DateTime? value) => Refresh();
    partial void OnNewDayChanged(DateTime? value) => Refresh();
    partial void OnToPersonChanged(User? value) => Refresh();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Moves), nameof(HasMoves), nameof(StayingText), nameof(HasStaying), nameof(Summary), nameof(MoveText))]
    [NotifyCanExecuteChangedFor(nameof(MoveCommand))]
    private DayReschedulePlan? _plan;

    public IReadOnlyList<DayMove> Moves => Plan?.Moves ?? Array.Empty<DayMove>();
    public bool HasMoves => Moves.Count > 0;
    public bool HasStaying => Plan is { Staying.Count: > 0 };
    public string StayingText => Plan is { } p ? "Stays: " + string.Join("\n", p.Staying) : string.Empty;

    /// <summary>"3 tasks to Fri 18 Dec · 1 with a clash".</summary>
    public string Summary => Plan is not { } p ? "Choose a day and where it goes."
        : p.Moves.Count == 0 ? $"{p.FromPerson} has no open visit or task on {PlanningText.Day(p.FromDay)} that can move."
        : !p.ChangesDay && !p.ChangesPerson ? "Choose a new date or a colleague."
        : $"{p.Moves.Count.Plural("task")} to {PlanningText.Day(p.ToDay)}{(p.ChangesPerson ? $", {p.ToPerson}" : "")}" +
          (p.Clashes == 0 ? " · no clashes" : $" · {p.Clashes} with a clash");

    public string MoveText => Plan is { Clashes: > 0 } ? "Move Anyway" : "Move Day";

    [ObservableProperty] private string? _errorMessage;

    /// <summary>The second step: the day moved, the drafts are shown.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsChoosing), nameof(Title), nameof(Lead))] private bool _isMoved;

    public bool IsChoosing => !IsMoved;
    public string Title => IsMoved ? "Tell the Sites" : "Reschedule Day";
    public string Lead => IsMoved ? "The day moved. Here is a draft message for each site. Olympus does not send them."
        : "Every open visit and task of one day moves together. Times of day do not change.";
    public BulkObservableCollection<SiteDraftRow> Drafts { get; } = new();

    /// <summary>Runs after the day moved, while the drafts are still open: the page reads its tasks again and offers Undo.</summary>
    public Action<DayReschedulePlan>? OnMoved { get; set; }

    private void Refresh()
    {
        if (!_ready || IsMoved) return;
        DayReschedulePlan? plan = null;
        ErrorMessage = Person is { } from && ToPerson is { } to && Day is { } day && NewDay is { } newDay
            ? Attempt(() => plan = DayReschedule.Preview(from, day, newDay, to), "Could not read the day.")
            : null;
        Plan = plan;
    }

    private bool CanMove() => Plan is { Moves.Count: > 0 } p && (p.ChangesDay || p.ChangesPerson) && !IsMoved;

    [RelayCommand(CanExecute = nameof(CanMove))]
    private void Move()
    {
        if (Plan is not { } plan) return;
        ErrorMessage = Attempt(() => plan = DayReschedule.Apply(plan, _actor), "Could not move the day.");
        if (ErrorMessage is not null) return;
        IReadOnlyList<LetterDraft> drafts = Array.Empty<LetterDraft>();
        var problem = Attempt(() => drafts = DayReschedule.Drafts(plan), "The day moved, but the messages could not be drafted.");
        Drafts.ReplaceAll(drafts.Select(d => new SiteDraftRow(d, CopyAsync, MailAsync)));
        IsMoved = true;
        MoveCommand.NotifyCanExecuteChanged();
        OnMoved?.Invoke(plan);
        ErrorMessage = problem;
        if (Drafts.Count == 0 && problem is null) Close();
    }

    private static async Task CopyAsync(SiteDraftRow row, Control? anchor)
    {
        var clipboard = TopLevel.GetTopLevel(anchor)?.Clipboard ?? ImageSeriesPicker.MainTopLevel()?.Clipboard;
        if (clipboard is null)
        {
            row.State = "Could not reach the clipboard.";
            return;
        }

        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, LetterDrafts.CopyText(row.Current));
        row.State = "Copied. Olympus did not send it.";
    }

    /// <summary>For tests: opens the draft's file instead of the mail app.</summary>
    internal Func<Control?, string, Task<bool>>? LaunchMail { get; set; }

    private async Task MailAsync(SiteDraftRow row, Control? anchor)
    {
        string? path = null;
        row.State = Attempt(() => path = EmailDraftFile.Write(LetterDrafts.ToEmail(row.Current)), "Could not write the email.");
        if (path is null) return;
        row.State = await LauncherService.OpenEmailDraftAsync(anchor, path, LaunchMail)
            ? "Opened as a draft in your mail app. Olympus did not send it."
            : $"Could not open the mail app. The email is saved as {path}.";
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = IsMoved });

    private static DateTime NextWorkingDay(DateTime day)
    {
        do day = day.AddDays(1); while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        return day;
    }

    /// <summary>Opens the dialog over a page; <paramref name="changed"/> runs after the move and after its Undo.</summary>
    public static void Show(DialogManager dialog, RescheduleDayViewModel viewModel, Action changed, Action<string> report)
    {
        UnitTabDialogs.Ensure<RescheduleDayView, RescheduleDayViewModel>(dialog);
        viewModel.OnMoved = plan =>
        {
            changed();
            UndoOffers.Offer(new ReversibleAction(DoneText(plan), () =>
            {
                if (viewModel.Attempt(() => DayReschedule.Undo(plan, viewModel._actor), "Could not undo that.") is { } problem) report(problem);
                changed();
            }));
        };
        dialog.CreateDialog(viewModel).Show();
    }

    private static string DoneText(DayReschedulePlan plan) =>
        $"{plan.Moves.Count.Plural("task")} moved to {PlanningText.Day(plan.ToDay)}{(plan.ChangesPerson ? $", {plan.ToPerson}" : "")}";
}
