using System;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// The board's filter bar (BRD-07, standards S2): the search (applied after <see cref="FilterBarState.SearchDelay"/> of quiet), the
/// Assignee chip, the day chip from the planning lane (BRD-10), Clear all, the result count and Group by (BRD-06) as the view switch.
/// A filter only shows and hides the cards already on the board (<see cref="BoardCardViewModel.IsShown"/>); it never rebuilds them.
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>Group by: no lanes, a lane per site, a lane per person (BRD-06).</summary>
    public const string GroupNone = "No lanes", GroupSite = "By site", GroupPerson = "By person";

    private const string AssigneeKey = "Assignee", DayKey = "Day";

    private bool _syncingAssignee;

    /// <summary>The task tabs' filter bar.</summary>
    public FilterBarState Filters { get; } = new();

    private void SetUpFilters()
    {
        Filters.SetViewModes(GroupNone, GroupSite, GroupPerson);
        Filters.Changed += (_, _) => OnFiltersChanged();
        Filters.PropertyChanged += OnFilterBarPropertyChanged;
    }

    private void OnFilterBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilterBarState.ViewMode))
        {
            OnPropertyChanged(nameof(GroupBy));
            if (ShowsTaskTools) ShowTasks();
        }
        else if (e.PropertyName == nameof(FilterBarState.HasActiveFilters))
        {
            OnPropertyChanged(nameof(IsFiltering));
        }
    }

    /// <summary>The Group by choice: <see cref="GroupNone"/>, <see cref="GroupSite"/> or <see cref="GroupPerson"/>.</summary>
    public string GroupBy
    {
        get => Filters.ViewMode ?? GroupNone;
        set => Filters.ViewMode = value;
    }

    /// <summary>What is typed in the search (the bar's box); it applies after the pause.</summary>
    public string FilterText
    {
        get => Filters.SearchText;
        set => Filters.SearchText = value ?? string.Empty;
    }

    public BulkObservableCollection<AssigneeChoice> Assignees { get; } = new();

    /// <summary>The Assignee chip's choice; "Everyone" (a null id) shows every card.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering))]
    private AssigneeChoice? _selectedAssignee;

    public bool IsFiltering => Filters.HasActiveFilters || DayFilter is not null;

    partial void OnSelectedAssigneeChanged(AssigneeChoice? value)
    {
        if (_syncingAssignee) return;
        if (Filters.Chip(AssigneeKey) is { } chip)
        {
            _syncingAssignee = true;
            chip.Choose(value?.UserId is null ? null : value.Label);
            _syncingAssignee = false;
        }

        ApplyFilter();
    }

    /// <summary>Clear all: the search, the Assignee and the day.</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        DayFilter = null;
        Filters.ClearAll();
        SelectedAssignee = Assignees.FirstOrDefault();
    }

    private void OnFiltersChanged()
    {
        if (!_syncingAssignee)
        {
            // The Assignee chip changed on the bar (or Clear all): the page's choice follows it.
            var label = Filters.ValueOf(AssigneeKey);
            _syncingAssignee = true;
            SelectedAssignee = Assignees.FirstOrDefault(a => label is null ? a.UserId is null : a.UserId is not null && a.Label == label)
                               ?? Assignees.FirstOrDefault();
            _syncingAssignee = false;
        }

        // The day chip turned off on the bar: the day filter goes with it.
        if (DayFilter is not null && !Filters.IsOn(DayKey)) DayFilter = null;
        ApplyFilter();
        ShowTray();
        OnPropertyChanged(nameof(IsFiltering));
    }

    /// <summary>The Tag chip (Q70): a task has the tags of its unit and its site.</summary>
    private TagFilter TagChip => field ??= new TagFilter(Filters);

    /// <summary>The Site group chip: a task belongs to its own site, else to its unit's.</summary>
    private SiteGroupFilter GroupChip => field ??= new SiteGroupFilter(Filters);

    private void LoadFilters() =>
        _ = Loading.Run("the people", () => CalendarTaskRepository.GetUsers(), users =>
        {
            var keep = SelectedAssignee?.UserId;
            Assignees.ReplaceAll(new[] { new AssigneeChoice(null, "Everyone") }
                .Concat(users.Select(u => new AssigneeChoice(u.UserId, u.DisplayName))));
            _syncingAssignee = true;
            Filters.AddChoice(AssigneeKey, "Assignee", Assignees.Where(a => a.UserId is not null).Select(a => a.Label).Distinct());
            TagChip.Refresh();
            GroupChip.Refresh();
            _syncingAssignee = false;
            SelectedAssignee = Assignees.FirstOrDefault(a => a.UserId == keep) ?? Assignees.First();
        });

    /// <summary>Shows and hides the cards for the filters now; the board is not rebuilt (BRD-07).</summary>
    private void ApplyFilter()
    {
        if (!ShowsTaskTools) return;
        foreach (var card in Board.AllColumns.SelectMany(c => c.Cards))
            if (card.Tag is CalendarTask task) card.IsShown = Matches(task);
        Board.CanCheck = ClientAccess.CanEdit(CurrentUser);
        Filters.SelectedCount = Board.CheckedCards.Count;
        UpdateSummary();
    }

    private bool Matches(CalendarTask task)
    {
        if (!MatchesPlan(task)) return false;
        if (!TagChip.Keep(Filters.Query, task.WorkSiteId, task.UnitId) || !GroupChip.Keep(Filters.Query, task.WorkSiteId)) return false;
        if (!IsMyTasks && SelectedAssignee?.UserId is { } userId && task.AssignedUserId != userId) return false;
        if (DayFilter is { } day && !(task.IsScheduled && task.StartAt < day.AddDays(1) && task.EndAt > day)) return false;
        if (string.IsNullOrWhiteSpace(Filters.Search)) return true;
        var text = Filters.Search;
        return new[] { task.Name, task.Description, task.LinkText, task.AssignedUserName, task.Notes, task.KindText }
            .Any(s => s.ContainsText(text, StringComparison.CurrentCultureIgnoreCase));
    }

    private void UpdateSummary()
    {
        var shown = _tasks.Count(Matches);
        var open = _tasks.Count(t => !t.IsCompleted);
        var waiting = _tasks.Count(t => t.IsAwaitingApproval);
        Summary = _tasks.Count == 0
            ? "No tasks"
            : $"{open} open" + (waiting > 0 ? $" · {waiting} awaiting approval" : "") + (IsFiltering ? $" · {shown} shown" : "");
        Filters.ResultText = IsFiltering ? $"{shown} of {_tasks.Count.Plural("task")}" : null;
        foreach (var lane in Board.Lanes)
            lane.CountText = lane.Columns.Sum(c => c.Cards.Count(card => card.IsShown)).Plural("card");
    }
}
