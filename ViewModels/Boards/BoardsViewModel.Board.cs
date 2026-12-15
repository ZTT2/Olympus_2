using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// The task tabs' board: the cards are built once per read (filters only show and hide them, BRD-07), laid out flat or in
/// swimlanes by site or by person (BRD-06), with skeleton cards while the board is read (BRD-09).
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>True while the selected tab's cards are being read: the board shows skeleton cards (BRD-09).</summary>
    [ObservableProperty] private bool _isBoardLoading;

    /// <summary>The day the planning lane filters the board to (BRD-10), shown as a removable chip; null for none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering))] private DateTime? _dayFilter;

    /// <summary>The lanes the user folded, by key, kept while the page lives.</summary>
    private readonly HashSet<string> _foldedLanes = new(StringComparer.Ordinal);

    partial void OnDayFilterChanged(DateTime? value)
    {
        if (value is { } day)
        {
            Filters.Add(new FilterChip(DayKey, day.ToString("ddd d MMM", CultureInfo.CurrentCulture)) { IsActive = true });
            ApplyFilter();
        }
        else if (Filters.Chip(DayKey) is { } chip)
        {
            chip.IsActive = false;
            Filters.Remove(chip);
        }

        foreach (var cell in WeekDays) cell.IsFilterDay = cell.Date == value;
    }

    /// <summary>A click on a day of the planning lane (BRD-10): the board shows that day's cards only; a second click shows all again.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void FilterToDay(WeekDayCell? day)
    {
        if (day is null) return;
        if (!ShowsTaskTools && Tabs.FirstOrDefault(t => t.Kind == BoardTabKind.Board) is { } board) SelectedTab = board;
        DayFilter = DayFilter == day.Date ? null : day.Date;
    }

    /// <summary>Builds the board from the tasks read: every card, shown or hidden by the filters, flat or in lanes.</summary>
    private void ShowTasks()
    {
        Board.IsReadOnly = false;
        var lanes = GroupBy == GroupNone ? null : LanesOf(_tasks);
        if (lanes is null)
        {
            Board.Show(ColumnsFor(_tasks, laneKey: null));
        }
        else
        {
            Board.ShowLanes(lanes.Select(group =>
            {
                var lane = new BoardLaneViewModel(group.Key, group.Title)
                {
                    Chip = group.Chip,
                    Tag = group.Tag,
                    IsOpen = !_foldedLanes.Contains(group.Key),
                };
                lane.Columns.ReplaceAll(ColumnsFor(group.Tasks, group.Key));
                lane.Folded = l =>
                {
                    if (l.IsOpen) _foldedLanes.Remove(l.Key);
                    else _foldedLanes.Add(l.Key);
                };
                return lane;
            }).ToList());
        }

        HasNoCards = _tasks.Count == 0;
        ApplyFilter();
        IsBoardLoading = false;
    }

    /// <summary>The columns of the selected board (or one per column type on My tasks) holding <paramref name="tasks"/>.</summary>
    private IEnumerable<BoardColumnViewModel> ColumnsFor(IReadOnlyList<CalendarTask> tasks, string? laneKey)
    {
        var prefix = laneKey is null ? string.Empty : laneKey + ":";
        if (SelectedBoard is not { } board)
            // My tasks: one column per column type, whatever each board calls its columns.
            return TaskCards.ByType(tasks, t => TaskCard(t, showBoard: true)).Select(c => laneKey is null ? c : Relabel(c, prefix));

        return board.Columns.Select(column =>
        {
            var cards = tasks.Where(t => t.ColumnId == column.Id).ToList();
            // The limit counts every card of the board's column, filtered out or not, and in any lane.
            var all = _tasks.Count(t => t.ColumnId == column.Id);
            var view = new BoardColumnViewModel($"{prefix}column:{column.Id}", column.Name)
            {
                // The type only when the name doesn't already say it ("To do" under a column named To do says nothing).
                Kind = BoardRules.TypeText(column.Type) is var type && !string.Equals(type, column.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) ? type : string.Empty,
                Tag = column,
                AddCommand = column.Type == BoardColumnType.Done ? null : AddTaskCommand,
                CountText = laneKey is null ? BoardRules.CountText(column, all) : cards.Count.ToString(CultureInfo.CurrentCulture),
                LimitReached = laneKey is null && BoardRules.LimitReached(column, all),
            };
            view.Cards.ReplaceAll(cards.Select(t => TaskCard(t, showBoard: false)));
            return view;
        }).ToList();
    }

    private static BoardColumnViewModel Relabel(BoardColumnViewModel column, string prefix)
    {
        var copy = new BoardColumnViewModel(prefix + column.Key, column.Name) { Tag = column.Tag, CountText = column.CountText };
        copy.Cards.ReplaceAll(column.Cards);
        return copy;
    }

    private sealed record LaneGroup(string Key, string Title, string? Chip, object? Tag, IReadOnlyList<CalendarTask> Tasks);

    /// <summary>The lanes for Group by: one per site (tasks with no site last) or one per person, by name.</summary>
    private List<LaneGroup> LanesOf(IReadOnlyList<CalendarTask> tasks)
    {
        if (GroupBy == GroupPerson)
            return tasks.GroupBy(t => t.AssignedUserId)
                .Select(g => new LaneGroup($"person:{g.Key.ToString(CultureInfo.InvariantCulture)}",
                    string.IsNullOrWhiteSpace(g.First().AssignedUserName) ? "No one" : g.First().AssignedUserName, null, g.Key, g.ToList()))
                .OrderBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

        return tasks.GroupBy(t => string.IsNullOrWhiteSpace(t.SiteName) ? null : t.SiteName!.Trim())
            .Select(g => new LaneGroup($"site:{g.Key ?? string.Empty}", g.Key ?? "No site", g.Key is null ? null : "Site", g.Key, g.ToList()))
            .OrderBy(l => l.Tag is null ? 1 : 0)
            .ThenBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// A card dropped into another person's lane (Group by person): the task is given to that person (administrators; a
    /// physicist's own tasks only stay theirs). Null when the drop is not a change of lane, else whether it was done.
    /// </summary>
    private bool? MoveToPersonLane(CalendarTask task, BoardColumnViewModel column, Action again)
    {
        if (GroupBy != GroupPerson || column.Lane?.Tag is not int userId || userId == task.AssignedUserId) return null;
        if (!IsAdmin)
        {
            NotifyUser("Boards", "Only an administrator can give a task to someone else", false);
            return false;
        }

        var copy = new CalendarTask(task) { AssignedUserId = userId, AssignedUserName = column.Lane.Title };
        if (task.IsScheduled && !ReferenceEquals(_confirmedLaneMove, task) && Planning.BookingGuard.Read(new[] { Booking.Of(copy, task.StartAt, task.EndAt) }).Any(w => w.Kind == BookingWarningKind.Away))
        {
            BookTask(copy, task.StartAt, task.EndAt, () =>
            {
                _confirmedLaneMove = task;
                again();
                _confirmedLaneMove = null;
                return true;
            });
            return false;   // the card stays where it is until Book Anyway
        }

        if (!Try("Boards", () => CalendarTaskRepository.SaveTask(copy, [], [], CurrentUser), failure: "Could not change the assignee.")) return false;
        task.AssignedUserId = userId;
        task.AssignedUserName = column.Lane.Title;
        return true;
    }
}
