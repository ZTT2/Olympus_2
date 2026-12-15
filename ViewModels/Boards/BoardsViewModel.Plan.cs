using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Records;
using Olympus_2.Services;
using Olympus_2.Views.Boards;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// The planning parts of the Boards page (ideas wave BRD): the card pills and menu items (Duplicate, Copy to Next Week, Mark
/// Blocked), the Blocked and Label filters, the Show card age and Show hours choices, and the bulk actions on ticked cards.
/// </summary>
public partial class BoardsViewModel
{
    private const string BlockedKey = "Blocked", LabelKey = "Label";

    /// <summary>Show card age (BRD.08): each open card shows how long it has been in its column.</summary>
    [ObservableProperty] private bool _showCardAge = BoardsViewStore.LoadShowAge();

    /// <summary>Show hours (BRD.05): the estimate on each card and each person's hours on the planning lane.</summary>
    [ObservableProperty] private bool _showHours = BoardsViewStore.LoadShowHours();

    partial void OnShowCardAgeChanged(bool value)
    {
        BoardsViewStore.SaveShowAge(value);
        if (ShowsTaskTools) ShowTasks();
    }

    partial void OnShowHoursChanged(bool value)
    {
        BoardsViewStore.SaveShowHours(value);
        if (ShowsTaskTools) ShowTasks();
        LoadWeek();
    }

    /// <summary>What a task card needs for its planning pills and menu items.</summary>
    private TaskCardPlan CardPlan => new(LabelsOf, DateTime.Now, ShowCardAge, ShowHours,
        DuplicateCardCommand, CopyCardToNextWeekCommand, MarkCardBlockedCommand, ClearCardBlockedCommand, CardDirectionsCommand);

    /// <summary>The task labels of a board (BRD.10); the starter labels for a board that never set them.</summary>
    private IReadOnlyList<TagDefinition> LabelsOf(int? boardId) =>
        TaskLabels.ForBoard(_boards.FirstOrDefault(b => b.Id == boardId)?.Labels);

    /// <summary>Every label name the open boards define, for the Label filter and the bulk Add label.</summary>
    public BulkObservableCollection<string> LabelChoices { get; } = new();

    private void SetUpPlanFilters()
    {
        Filters.AddToggle(BlockedKey, "Blocked", FilterChip.Bad);
        Board.CheckedChanged += (_, _) => OnCheckedChanged();
        Filters.ClearSelectionRequested += (_, _) => Board.ClearChecked();
    }

    /// <summary>After the boards are read: the Label filter offers the labels they define.</summary>
    private void UpdateLabelChoices()
    {
        var names = _boards.SelectMany(b => TaskLabels.ForBoard(b.Labels)).Select(l => l.Name)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        LabelChoices.ReplaceAll(names);
        var keep = Filters.ValueOf(LabelKey);
        var chip = Filters.AddChoice(LabelKey, "Label", names);
        if (keep is not null && names.Contains(keep)) chip.Choose(keep);
    }

    /// <summary>The Blocked and Label filters.</summary>
    private bool MatchesPlan(CalendarTask task)
    {
        if (Filters.IsOn(BlockedKey) && !task.IsBlocked) return false;
        return Filters.ValueOf(LabelKey) is not { } label || task.LabelNames.Contains(label, StringComparer.CurrentCultureIgnoreCase);
    }

    // ------------------------------------------------------------------ card menu items

    [RelayCommand]
    private void DuplicateCard(BoardCardViewModel? card) => CopyCard(card, 0);

    [RelayCommand]
    private void CopyCardToNextWeek(BoardCardViewModel? card)
    {
        if (card?.Tag is CalendarTask { IsScheduled: true } task)
            BookTask(task, task.StartAt.AddDays(7), task.EndAt.AddDays(7), () =>
            {
                CopyCard(card, 7);
                return true;
            });
    }

    private void CopyCard(BoardCardViewModel? card, int days)
    {
        if (card?.Tag is not CalendarTask task) return;
        var copyId = 0;
        if (!Try("Boards", () => copyId = CalendarTaskRepository.DuplicateTask(task.Id, days, CurrentUser), failure: "Could not copy the task.")) return;
        TasksChanged();
        OfferUndo(days == 0 ? "Task duplicated" : "Task copied to next week", () => CalendarTaskRepository.DeleteTask(copyId, CurrentUser));
    }

    [RelayCommand]
    private void MarkCardBlocked(BoardCardViewModel? card)
    {
        if (card?.Tag is not CalendarTask task) return;
        AskBlockedReason(task.Name, (reason, note) => SetBlocked([task.Id], reason, note));
    }

    [RelayCommand]
    private void ClearCardBlocked(BoardCardViewModel? card)
    {
        if (card?.Tag is CalendarTask task) SetBlocked([task.Id], null, null);
    }

    private void AskBlockedReason(string what, Action<string, string?> done)
    {
        var dialog = new BlockedReasonViewModel(what, Dialog);
        Dialog.CreateDialog(dialog).Dismissible().WithSuccessCallback(_ =>
        {
            if (dialog.IsConfirmed) done(dialog.Reason, dialog.Note);
        }).Show();
    }

    private void SetBlocked(IReadOnlyList<int> taskIds, string? reason, string? note)
    {
        if (!Try("Boards", () =>
            {
                foreach (var id in taskIds) CalendarTaskRepository.SetBlocked(id, reason, note, CurrentUser);
            }, failure: "Could not change the task.")) return;
        NotifyUser("Boards", reason is null ? "Blocked cleared" : $"{taskIds.Count.Plural("task")} marked blocked: {reason}");
        TasksChanged();
    }

    // ------------------------------------------------------------------ bulk actions on ticked cards (BRD.11)

    /// <summary>The bulk bar's Move to choices: the selected board's columns.</summary>
    public IReadOnlyList<BulkChoice> BulkMoveChoices =>
        BulkColumns.Select(c => new BulkChoice(c.Name, new RelayCommand(() => BulkMoveTo(c)))).ToList();

    /// <summary>The bulk bar's Add label choices: every label of the open boards.</summary>
    public IReadOnlyList<BulkChoice> BulkLabelChoices =>
        LabelChoices.Select(l => new BulkChoice(l, new RelayCommand(() => BulkAddLabel(l)))).ToList();

    private void OnCheckedChanged()
    {
        Filters.SelectedCount = Board.CheckedCards.Count;
        OnPropertyChanged(nameof(BulkMoveChoices));
        OnPropertyChanged(nameof(BulkLabelChoices));
    }

    private List<CalendarTask> CheckedTasks => Board.CheckedCards.Select(c => c.Tag).OfType<CalendarTask>().ToList();

    /// <summary>The selected board's columns, for Move to.</summary>
    public IReadOnlyList<TaskBoardColumn> BulkColumns => SelectedBoard?.Columns ?? (IReadOnlyList<TaskBoardColumn>)Array.Empty<TaskBoardColumn>();

    [RelayCommand]
    private void BulkMoveTo(TaskBoardColumn? column)
    {
        var tasks = CheckedTasks;
        if (column is null || tasks.Count == 0) return;
        var moved = new List<(int Id, int Column)>();
        var refused = 0;
        Try("Boards", () =>
        {
            foreach (var task in tasks)
            {
                if (task.ColumnId == column.Id) continue;
                var result = CalendarTaskRepository.MoveTask(task.Id, column.Id, -1, CurrentUser);
                if (result.Moved) moved.Add((task.Id, task.ColumnId));
                else refused++;
            }
        }, failure: "Could not move the tasks.");
        Board.ClearChecked();
        TasksChanged();
        if (moved.Count == 0)
        {
            NotifyUser("Boards", refused > 0 ? "No task could be moved there" : "The tasks are already there", false);
            return;
        }

        OfferUndo($"{moved.Count.Plural("task")} moved to {column.Name}" + (refused > 0 ? $"; {refused} refused" : ""), () =>
        {
            foreach (var (id, from) in moved.Where(m => m.Column != 0)) CalendarTaskRepository.MoveTask(id, from, -1, CurrentUser, runRules: false);
        });
    }

    [RelayCommand]
    private void BulkAddLabel(string? label)
    {
        var ids = CheckedTasks.Select(t => t.Id).ToList();
        if (string.IsNullOrWhiteSpace(label) || ids.Count == 0) return;
        var changed = 0;
        if (!Try("Boards", () => changed = CalendarTaskRepository.SetLabel(ids, label, remove: false, CurrentUser), failure: "Could not add the label.")) return;
        Board.ClearChecked();
        TasksChanged();
        OfferUndo($"Label \"{label}\" added to {changed.Plural("task")}", () => CalendarTaskRepository.SetLabel(ids, label, remove: true, CurrentUser));
    }

    [RelayCommand]
    private void BulkMarkBlocked()
    {
        var ids = CheckedTasks.Select(t => t.Id).ToList();
        if (ids.Count == 0) return;
        AskBlockedReason(ids.Count.Plural("task"), (reason, note) =>
        {
            SetBlocked(ids, reason, note);
            Board.ClearChecked();
        });
    }

    private void RegisterPlanDialogs()
    {
        Dialog.Register<BlockedReasonView, BlockedReasonViewModel>();
        Dialog.Register<BoardFlowView, BoardFlowViewModel>();
    }

    // ------------------------------------------------------------------ hours and capacity (BRD.05, shared block #13)

    private List<Models.Planning.LoadItem> _weekLoad = new();

    /// <summary>The hours one person can work in a day; a day with more shows the person's hours in red.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CapacityChoices))] private double _dayCapacity = BoardsViewStore.LoadCapacity();

    partial void OnDayCapacityChanged(double value)
    {
        BoardsViewStore.SaveCapacity(value);
        LoadWeek();
    }

    /// <summary>The ⋯ menu's Day capacity choices; the one in use is ticked.</summary>
    public IReadOnlyList<CapacityChoice> CapacityChoices =>
        Models.Planning.WorkLoad.CapacityChoices.Select(h => new CapacityChoice(Models.Planning.WorkLoad.HoursText(h), Math.Abs(h - DayCapacity) < 0.01,
            new RelayCommand(() => DayCapacity = h))).ToList();

    /// <summary>Each day of the planning lane shows each person's hours (an Away task: "away").</summary>
    private void ShowDayLoads(IReadOnlyList<CalendarTask> tasks, IReadOnlyList<Sites> sites)
    {
        _weekLoad = TaskLoad.Items(tasks);
        var siteById = sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value);
        foreach (var day in WeekDays)
        {
            if (!ShowHours)
            {
                day.Loads.ReplaceAll(Array.Empty<CardPill>());
                continue;
            }

            day.Loads.ReplaceAll(Models.Planning.WorkLoad.For(_weekLoad, day.Date).Select(load =>
            {
                var initials = string.Concat(load.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));
                var over = Models.Planning.WorkLoad.IsOverbooked(load, DayCapacity);
                var text = load.IsAway && load.Hours <= 0 ? $"{initials} away" : $"{initials} {Models.Planning.WorkLoad.HoursText(load.Hours)}";
                var tip = load.IsAway
                    ? $"{load.Name} is away" + (load.Hours > 0 ? $" but has {Models.Planning.WorkLoad.HoursText(load.Hours)} planned" : "")
                    : $"{load.Name}: {Models.Planning.WorkLoad.HoursText(load.Hours)} of {Models.Planning.WorkLoad.HoursText(DayCapacity)}";
                return new CardPill(text, over ? "Bad" : load.IsAway ? "Neutral" : "Ok", tip);
            }).Concat(RoutePills(tasks, day.Date, siteById)));
        }
    }

    /// <summary>
    /// Route order (BRD.06, shared block #15): for each person with two or more sites to visit that day, a pill with the
    /// suggested order and the estimated distance (tooltip: each leg).
    /// </summary>
    private static IEnumerable<CardPill> RoutePills(IReadOnlyList<CalendarTask> tasks, DateTime day, IReadOnlyDictionary<int, Sites> sites)
    {
        foreach (var person in tasks.Where(t => t.IsScheduled && t.StartAt < day.AddDays(1) && t.EndAt > day && t.WorkSiteId is not null)
                     .GroupBy(t => t.AssignedUserId))
        {
            var stops = person.OrderBy(t => t.StartAt).Select(t => t.WorkSiteId!.Value).Distinct()
                .Select(id => sites.TryGetValue(id, out var s) ? new Models.Planning.RouteStop(id, s.Name ?? "Site", s.Latitude, s.Longitude) : null)
                .OfType<Models.Planning.RouteStop>().ToList();
            if (stops.Count < 2) continue;
            var plan = Models.Planning.RouteOrder.Plan(stops);
            var legs = string.Join("\n", plan.Legs.Select(l => $"{l.From.Name} → {l.To.Name}: {Models.Planning.RouteOrder.KilometresText(l.Kilometres)}"));
            var missing = plan.WithoutLocation.Count == 0 ? "" : $"\nNo location: {string.Join(", ", plan.WithoutLocation.Select(s => s.Name))}";
            var name = person.First().AssignedUserName;
            yield return new CardPill($"Route {Models.Planning.RouteOrder.KilometresText(plan.TotalKilometres)}", "Info",
                $"Suggested route for {name}: {plan.Text}\n{legs}{missing}\nEstimate from the sites' map locations, not a road map.");
        }
    }

    /// <summary>". Dana is over capacity on Tue 3 Mar" after a drop that overbooks the person; empty otherwise.</summary>
    private string OverbookedText(CalendarTask task)
    {
        if (TaskLoad.Item(task) is not { } added || added.Hours <= 0) return string.Empty;
        var others = _weekLoad.Where(i => !(i.PersonId == added.PersonId && i.Start == added.Start && i.Hours == added.Hours)).ToList();
        var over = Models.Planning.WorkLoad.OverbookedBy(others, added, DayCapacity);
        return over.Count == 0 ? string.Empty
            : $". {task.AssignedUserName} is over capacity on {over[0].Day.ToString("ddd d MMM", System.Globalization.CultureInfo.CurrentCulture)}";
    }
}

/// <summary>One choice of a bulk-bar menu (a column to move to, a label to add) with the command that applies it.</summary>
public sealed record BulkChoice(string Label, System.Windows.Input.ICommand Command);

/// <summary>A Day capacity choice of the ⋯ menu ("8 h"), ticked when in use.</summary>
public sealed record CapacityChoice(string Label, bool IsChosen, System.Windows.Input.ICommand Command);
