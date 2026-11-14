using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;

namespace Olympus_2.ViewModels;

/// <summary>A choice in the Schedule's Board filter; a null <see cref="BoardId"/> is "All boards".</summary>
public sealed record BoardFilterChoice(int? BoardId, string Label)
{
    public override string ToString() => Label;
}

/// <summary>The Schedule's links to the Boards page: one board's tasks, the tasks with no date yet, and Open Boards.</summary>
public partial class DashboardViewModel
{
    public BulkObservableCollection<BoardFilterChoice> BoardFilters { get; } = new();

    /// <summary>The filter is offered only when there is more than one board to choose from.</summary>
    public bool HasBoardFilters => BoardFilters.Count > 2;

    [ObservableProperty] private BoardFilterChoice? _selectedBoardFilter;

    /// <summary>The board the Schedule is limited to; null for every board.</summary>
    private int? BoardFilterId => SelectedBoardFilter?.BoardId;

    private bool _loadingBoardFilters;

    partial void OnSelectedBoardFilterChanged(BoardFilterChoice? value)
    {
        if (_loadingBoardFilters) return;
        BuildMonth();
        BuildWeek();
        RefreshTasks();
    }

    /// <summary>Open tasks with no date that the signed-in account would see on the Schedule if they had one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UnscheduledText))]
    private int _unscheduledCount;

    public string UnscheduledText => UnscheduledCount switch
    {
        0 => string.Empty,
        1 => "1 task has no date yet. It is on its board.",
        _ => $"{UnscheduledCount} tasks have no date yet. They are on their boards."
    };

    /// <summary>Opens the Boards page; set by the shell (the page has no reference to it).</summary>
    public Action? OpenBoards { get; set; }

    [RelayCommand]
    private void OpenBoardsPage() => OpenBoards?.Invoke();

    /// <summary>Reads the boards for the filter (keeping the chosen one) and counts the tasks with no date.</summary>
    private void LoadBoardFilters()
    {
        var user = CurrentUser;
        _ = Loading.Run("the boards",
            () => (Boards: TaskBoardManager.GetBoards(), Unscheduled: CalendarTaskRepository.CountUnscheduled(user)),
            data =>
            {
                var keep = SelectedBoardFilter?.BoardId;
                _loadingBoardFilters = true;
                BoardFilters.ReplaceAll(new[] { new BoardFilterChoice(null, "All boards") }
                    .Concat(data.Boards.Select(b => new BoardFilterChoice(b.Id, b.Name))));
                SelectedBoardFilter = BoardFilters.FirstOrDefault(f => f.BoardId == keep) ?? BoardFilters[0];
                _loadingBoardFilters = false;
                OnPropertyChanged(nameof(HasBoardFilters));
                if (keep is not null && SelectedBoardFilter?.BoardId != keep)
                {
                    // The board the Schedule was limited to is gone (closed): show every board's tasks again.
                    BuildMonth();
                    BuildWeek();
                    RefreshTasks();
                }

                UnscheduledCount = data.Unscheduled;
            });
    }
}
