using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Boards;

/// <summary>One item of a task checklist (BRD.01): "Pack MR phantom", ticked or not.</summary>
public sealed record ChecklistItem(string Text, bool IsDone);

/// <summary>
/// The task checklist (BRD.01), stored as text in <c>CalendarTasks.Checklist</c>: one item a line, "[x] " for a ticked item
/// and "[ ] " for one not ticked. Plain text so that the audit trail and an older installation can read it.
/// </summary>
public static class TaskChecklist
{
    public const string DonePrefix = "[x] ", OpenPrefix = "[ ] ";

    /// <summary>The most items a checklist keeps.</summary>
    public const int MaxItems = 50;

    public static List<ChecklistItem> Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return new List<ChecklistItem>();
        var items = new List<ChecklistItem>();
        foreach (var raw in stored.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("[x]", StringComparison.OrdinalIgnoreCase)) items.Add(new ChecklistItem(line[3..].Trim(), true));
            else if (line.StartsWith("[ ]", StringComparison.Ordinal)) items.Add(new ChecklistItem(line[3..].Trim(), false));
            else items.Add(new ChecklistItem(line, false));
        }

        return items.Where(i => i.Text.Length > 0).Take(MaxItems).ToList();
    }

    /// <summary>The stored text of <paramref name="items"/>; null for no item.</summary>
    public static string? Format(IEnumerable<ChecklistItem> items)
    {
        var lines = items.Where(i => !string.IsNullOrWhiteSpace(i.Text)).Take(MaxItems)
            .Select(i => (i.IsDone ? DonePrefix : OpenPrefix) + i.Text.Trim().Replace("\r", " ").Replace("\n", " ")).ToList();
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    /// <summary>"2 of 4" for a checklist with items; null for none.</summary>
    public static string? ProgressText(IReadOnlyCollection<ChecklistItem> items) =>
        items.Count == 0 ? null : $"{items.Count(i => i.IsDone).ToString(CultureInfo.CurrentCulture)} of {items.Count.ToString(CultureInfo.CurrentCulture)}";

    /// <summary>The same items, none ticked (a copied or repeated task starts its checklist again).</summary>
    public static string? Reset(string? stored) => Format(Parse(stored).Select(i => i with { IsDone = false }));
}

/// <summary>
/// Task labels (BRD.10), the Boards use of the shared record tags (<see cref="RecordTags"/>): a board defines its labels in
/// <c>TaskBoards.Labels</c> (<see cref="TagPalette"/> text); a task's labels are its record tags under <see cref="Entity"/>.
/// A board that never set its labels (NULL) offers <see cref="StarterLabels"/>.
/// </summary>
public static class TaskLabels
{
    /// <summary>The audit-trail entity name of a calendar task, under which its tags are stored.</summary>
    public const string Entity = "CalendarTask";

    public static IReadOnlyList<TagDefinition> StarterLabels { get; } = new[]
    {
        new TagDefinition("Urgent", "Bad"), new TagDefinition("Client request", "Info"), new TagDefinition("Parts", "Warn"),
    };

    public static List<TagDefinition> ForBoard(string? stored) => TagPalette.Parse(stored, StarterLabels);
}

/// <summary>
/// Why a blocked task is stuck (BRD.07). The values are the follow-ups' "waiting on" reasons (shared block #11), so the two
/// pages say the same; a note says more.
/// </summary>
public static class BlockedReasons
{
    /// <summary>The same reasons as a follow-up's Waiting on (shared block 11).</summary>
    public static IReadOnlyList<string> All => WaitingReasons.All;

    /// <summary>"Blocked: Parts (back order to 12 Jan)".</summary>
    public static string Text(string reason, string? note) =>
        string.IsNullOrWhiteSpace(note) ? $"Blocked: {reason}" : $"Blocked: {reason} ({note.Trim()})";
}

/// <summary>Recurring tasks (BRD.02): a task that repeats makes its next card when it is approved.</summary>
public static class TaskRepeat
{
    /// <summary>The intervals the editor offers, in months; null is "Does not repeat".</summary>
    public static IReadOnlyList<int?> Choices { get; } = new int?[] { null, 1, 3, 6, 12, 24 };

    public static string Text(int? months) => months switch
    {
        null or <= 0 => "Does not repeat",
        1 => "Every month",
        12 => "Every year",
        24 => "Every 2 years",
        var m => $"Every {m.Value.ToString(CultureInfo.CurrentCulture)} months"
    };

    /// <summary>
    /// The next card's dates: a dated task moves on by <paramref name="months"/> (keeping its time and length); an undated one
    /// stays undated (null).
    /// </summary>
    public static (DateTime Start, DateTime End)? NextDates(bool isScheduled, DateTime startAt, DateTime endAt, int months)
    {
        if (!isScheduled || months <= 0) return null;
        var start = startAt.AddMonths(months);
        return (start, start + (endAt > startAt ? endAt - startAt : TimeSpan.FromHours(1)));
    }

    /// <summary>The hint under the Repeats box: when the next card comes and to whom.</summary>
    public static string NextCardText(bool isScheduled, DateTime startAt, int months, string? assignee)
    {
        var when = isScheduled ? startAt.AddMonths(months).ToString("MMM yyyy", CultureInfo.CurrentCulture) : "no date yet";
        var who = string.IsNullOrWhiteSpace(assignee) ? string.Empty : $", assigned to {assignee}";
        return $"When this task is approved, the next card is made: {when}{who}.";
    }
}

/// <summary>Card age (BRD.08): whole days a card has been in its column, and whether the column's age limit is passed.</summary>
public static class CardAge
{
    public static int DaysIn(DateTime? columnSince, DateTime createdAt, DateTime now)
    {
        var since = columnSince ?? (createdAt == default ? now : createdAt);
        return Math.Max(0, (now.Date - since.Date).Days);
    }

    /// <summary>"New today", "1 day", "5 days" in the column.</summary>
    public static string Text(int days) => days == 0 ? "New today" : days.Plural("day");

    /// <summary>True when the column has an age limit and the card has been there longer.</summary>
    public static bool IsStale(int days, int? limitDays) => limitDays is { } limit && limit > 0 && days > limit;
}

/// <summary>Calendar tasks as items of the shared hours and load block (BRD.05, <see cref="WorkLoad"/>).</summary>
public static class TaskLoad
{
    /// <summary>The load item of a dated task (an Away task makes its person's capacity 0 on its days).</summary>
    public static LoadItem? Item(CalendarTask task) =>
        !task.IsScheduled ? null
        : new LoadItem(task.AssignedUserId, task.AssignedUserName, task.StartAt, task.EndAt, task.EstimateHours ?? 0, task.Kind == TaskKind.Away);

    public static List<LoadItem> Items(IEnumerable<CalendarTask> tasks) => tasks.Select(Item).OfType<LoadItem>().ToList();
}
