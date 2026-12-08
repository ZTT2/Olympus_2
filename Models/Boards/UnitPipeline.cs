using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Boards;

/// <summary>A unit in the unit pipeline: its due item, its work state and the first open task linked to it.</summary>
public sealed record PipelineUnit(DueItem Due, WorkState State, CalendarTask? Task)
{
    /// <summary>True for a unit whose test is due or overdue and that has no task yet: it can be given one.</summary>
    public bool CanSchedule => State is WorkState.Overdue or WorkState.DueSoon;
}

/// <summary>One column of the unit pipeline: a work state and the units in it, most urgent first.</summary>
public sealed record PipelineColumn(WorkState State, string Name, IReadOnlyList<PipelineUnit> Units);

/// <summary>
/// The unit pipeline: units in columns by work state. It derives nothing itself: the states come from
/// <see cref="UnitWork"/> and the dates from <see cref="TestSchedule"/>. Units that need nothing (tested and not due,
/// report sent, not scheduled) are not on it.
/// </summary>
public static class UnitPipeline
{
    /// <summary>The columns, left to right: what is waiting, then the work under way, then what waits on someone else.</summary>
    public static IReadOnlyList<WorkState> States { get; } = new[]
    {
        WorkState.Overdue, WorkState.DueSoon, WorkState.Scheduled, WorkState.BeingTested, WorkState.ReportBeingFinalized,
        WorkState.AwaitingService, WorkState.AwaitingRetest
    };

    /// <summary>Puts every unit of <paramref name="schedule"/> whose state is a pipeline column in that column.</summary>
    public static List<PipelineColumn> Build(IReadOnlyList<DueItem> schedule, IReadOnlyDictionary<int, WorkState> states,
        IReadOnlyList<CalendarTask> openUnitTasks)
    {
        var firstTask = new Dictionary<int, CalendarTask>();
        foreach (var task in openUnitTasks)
            if (task.UnitId is { } unitId) firstTask.TryAdd(unitId, task);

        var byState = States.ToDictionary(s => s, _ => new List<PipelineUnit>());
        foreach (var item in schedule)
        {
            if (item.Unit.id is not { } id || !states.TryGetValue(id, out var state) || !byState.TryGetValue(state, out var units)) continue;
            units.Add(new PipelineUnit(item, state, firstTask.GetValueOrDefault(id)));
        }

        return States.Select(state => new PipelineColumn(state, UnitWork.Text(state),
            byState[state].OrderBy(u => u.Due.NextDue ?? DateTime.MinValue)
                .ThenBy(u => u.Due.UnitLabel, StringComparer.CurrentCultureIgnoreCase).ToList())).ToList();
    }

    /// <summary>Reads the units, their due dates, their work states and their open tasks, and builds the pipeline.</summary>
    public static List<PipelineColumn> Load(DateTime today)
    {
        var schedule = TestSchedule.GetSchedule(EquipmentManager.GetUnits().Where(u => !u.IsRetired), EquipmentManager.GetSites(), today);
        return Build(schedule, UnitWork.For(schedule), CalendarTaskRepository.GetOpenUnitTasks());
    }
}
