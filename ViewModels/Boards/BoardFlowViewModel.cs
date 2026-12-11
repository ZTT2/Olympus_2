using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Boards;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>A week bar of the flow dialog: its label, count and the bar's share of the busiest week (0–100).</summary>
public sealed record FlowWeekRow(string Label, int Completed, double Percent);

/// <summary>
/// Board flow (BRD.16), a read-only dialog: cycle time, throughput per week, cards per column and the longest-open cards of one
/// board. The page reads the tasks; this only shows <see cref="BoardFlow"/>.
/// </summary>
public sealed partial class BoardFlowViewModel : ObservableObject
{
    private readonly DialogManager _dialogManager;

    public BoardFlowViewModel(string boardName, BoardFlow flow, DialogManager dialogManager)
    {
        _dialogManager = dialogManager;
        Title = $"Flow · {boardName}";
        Flow = flow;
        Weeks = flow.Weeks.Select(w => new FlowWeekRow(w.Label, w.Completed, 100.0 * w.Completed / flow.MaxWeek)).ToList();
    }

    public string Title { get; }
    public string Lead => $"The last {BoardFlow.WeekCount} weeks, from the tasks' own dates.";
    public BoardFlow Flow { get; }
    public IReadOnlyList<FlowWeekRow> Weeks { get; }
    public bool HasLongestOpen => Flow.LongestOpen.Count > 0;

    [RelayCommand]
    private void Close() => _dialogManager.Close(this);
}
