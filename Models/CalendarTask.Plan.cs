using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Records;

namespace Olympus_2.Models;

/// <summary>
/// The planning parts of a calendar task (ideas wave BRD.01–BRD.13): its checklist, how it repeats, its task labels, a
/// blocked reason, an estimate in hours, when its card entered its column, and the task it waits on.
/// </summary>
public partial class CalendarTask
{
    /// <summary>The task checklist as stored (one item a line, "[x] " or "[ ] " first); null for none (BRD.01).</summary>
    public string? Checklist { get; set; }

    /// <summary>Months to the next card when the task is approved; null when it does not repeat (BRD.02).</summary>
    public int? RepeatMonths { get; set; }

    /// <summary>
    /// The task labels joined with ";" ("Urgent;Parts"), read from the task's record tags (BRD.10). On save, null leaves the tags
    /// as they are and "" removes them all.
    /// </summary>
    public string? Labels { get; set; }

    /// <summary>Why the work is stuck, one of <see cref="BlockedReasons.All"/>; null when the task is not blocked (BRD.07).</summary>
    public string? BlockedReason { get; set; }

    /// <summary>More about the block ("back order to 12 Jan"); kept only while the task is blocked.</summary>
    public string? BlockedNote { get; set; }

    /// <summary>"Blocked: Parts (back order to 12 Jan)"; null when not blocked.</summary>
    public string? BlockedText => IsBlocked ? BlockedReasons.Text(BlockedReason!, BlockedNote) : null;

    /// <summary>The estimate in hours; null for none (BRD.05).</summary>
    public double? EstimateHours { get; set; }

    /// <summary>When the card entered its column (null for a card from before BRD.08: its creation counts).</summary>
    public DateTime? ColumnSince { get; set; }

    /// <summary>When the task was created (read with the task, never written here).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>The task this one waits on (BRD.13); null for none.</summary>
    public int? WaitingOnTaskId { get; set; }

    // Read with the task, never written: the waited-on task's name and whether it is completed, and the column's age limit.
    public string? WaitingOnName { get; set; }
    public bool WaitingOnDone { get; set; }
    public int? ColumnAgeLimitDays { get; set; }

    public bool IsBlocked => !string.IsNullOrWhiteSpace(BlockedReason);

    /// <summary>True while the task waits on another task that is not completed yet: it stays undated.</summary>
    public bool IsWaiting => WaitingOnTaskId is not null && !WaitingOnDone;

    public IReadOnlyList<ChecklistItem> ChecklistItems => TaskChecklist.Parse(Checklist);

    /// <summary>"2 of 4" for a task with a checklist; null otherwise.</summary>
    public string? ChecklistText => TaskChecklist.ProgressText(ChecklistItems);

    public IReadOnlyList<string> LabelNames => RecordTags.Split(Labels);

    /// <summary>Whole days the card has been in its column.</summary>
    public int DaysInColumn(DateTime now) => CardAge.DaysIn(ColumnSince, CreatedAt, now);

    /// <summary>"Waiting on: Service visit" while waiting; null otherwise.</summary>
    public string? WaitingText => IsWaiting ? $"Waiting on: {WaitingOnName ?? "another task"}" : null;

    private void CopyPlanFrom(CalendarTask other)
    {
        Checklist = other.Checklist;
        RepeatMonths = other.RepeatMonths;
        Labels = other.Labels;
        BlockedReason = other.BlockedReason;
        BlockedNote = other.BlockedNote;
        EstimateHours = other.EstimateHours;
        ColumnSince = other.ColumnSince;
        CreatedAt = other.CreatedAt;
        WaitingOnTaskId = other.WaitingOnTaskId;
        WaitingOnName = other.WaitingOnName;
        WaitingOnDone = other.WaitingOnDone;
        ColumnAgeLimitDays = other.ColumnAgeLimitDays;
    }
}
