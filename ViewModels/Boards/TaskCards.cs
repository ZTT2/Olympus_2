using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using Olympus_2.Models;
using Lucide.Avalonia;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Records;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// How a calendar task becomes a board card, and how tasks are laid out by column type when the board shown is not
/// one stored board (My tasks, a unit's tasks). Shared by every view that shows tasks as cards.
/// </summary>
public static class TaskCards
{
    /// <summary>
    /// The card of <paramref name="task"/> for <paramref name="user"/>; <paramref name="notSynced"/> shows its Not synced badge. With <paramref name="showBoard"/> its detail
    /// line starts with the board and column, for a view that mixes boards. <paramref name="approve"/> is offered on
    /// the card only to an administrator and only while the task awaits approval. <paramref name="showLink"/> is false
    /// where the view is already about the thing the task is linked to (a unit's own tasks).
    /// </summary>
    public static BoardCardViewModel Create(CalendarTask task, User user, bool showBoard, ICommand? open, ICommand? approve, bool showLink = true,
        bool notSynced = false, ICommand? workspace = null, ICommand? work = null, TaskCardPlan? plan = null)
    {
        var hasSite = task.WorkSiteId is not null;
        var workText = WorkText(task);
        var detail = string.Join(" · ", new[] { showBoard ? $"{task.BoardName}: {task.ColumnName}" : null, showLink ? task.LinkText : null }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        var (flag, kind) = task.IsFinished ? ("Approved", BoardFlagKind.Pass)
            : task.IsAwaitingApproval ? ("Awaiting approval", BoardFlagKind.Warning)
            : task.IsOverdue ? ("Overdue", BoardFlagKind.Fail)
            : ((string?)null, BoardFlagKind.Neutral);
        var canApprove = approve is not null && Permissions.Has(user, Permission.ApproveTasks) && task.IsAwaitingApproval;
        return new BoardCardViewModel($"task:{task.Id.ToString(CultureInfo.InvariantCulture)}", task.Name)
        {
            Detail = detail,
            Chip = task.CardDateText,
            Flag = flag,
            FlagKind = kind,
            Initials = task.AssigneeInitials,
            PersonName = task.AssignedUserName,
            CanMove = BoardRules.CanChange(user, task.AssignedUserId),
            ActionText = canApprove ? "Approve" : null,
            ActionCommand = canApprove ? approve : null,
            OpenCommand = open,
            Tag = task,
            NotSynced = notSynced,
            KindText = task.Kind == TaskKind.Task ? null : task.KindText,
            WorkspaceCommand = hasSite ? workspace : null,
            WorkText = work is null ? null : workText,
            WorkCommand = workText is null ? null : work,
            Progress = task.VisitProgressText,
            Pills = Pills(task, plan),
            MenuItems = plan is null ? Array.Empty<CardMenuItem>()
                : DirectionsItem(task, plan).Concat(BoardRules.CanChange(user, task.AssignedUserId) ? MenuItems(task, plan) : Array.Empty<CardMenuItem>()).ToList(),
        };
    }

    /// <summary>
    /// The planning pills of a card (ideas wave BRD): Blocked, the task labels in their board tones, Waiting on, the checklist
    /// progress, the estimate, and the card age (amber past the column's age limit).
    /// </summary>
    public static IReadOnlyList<CardPill> Pills(CalendarTask task, TaskCardPlan? plan)
    {
        var pills = new List<CardPill>();
        if (task.CoverMark is { } cover) pills.Add(new CardPill(cover, "Info", $"{cover}: {task.AssignedUserName} is away. The task stays assigned to them."));
        if (task.BlockedText is { } blocked) pills.Add(new CardPill(BlockedReasons.Text(task.BlockedReason!, null), "Bad", blocked));
        var labels = plan?.LabelsOf(task.BoardId) ?? TaskLabels.StarterLabels;
        pills.AddRange(task.LabelNames.Select(name => new CardPill(name, TagPalette.ToneOf(labels, name), "Label")));
        if (task.WaitingText is { } waiting) pills.Add(new CardPill("Waiting", "Neutral", waiting));
        // The site's Confirm or Ask to Move from its Client Dashboard (BRD.17), while the task is still planned.
        if (task.SiteAnswer is { } answer && !task.IsCompleted) pills.Add(new CardPill(answer.ShortText, answer.Tone, answer.Text));
        if (task.ChecklistText is { } checklist)
            pills.Add(new CardPill(checklist, task.ChecklistItems.All(i => i.IsDone) ? "Ok" : "Neutral", $"Checklist: {checklist} done"));
        if (task.EstimateHours is > 0 && plan?.ShowHours != false)
            pills.Add(new CardPill(Models.Planning.WorkLoad.HoursText(task.EstimateHours.Value), "Neutral", "Estimate"));
        if (plan is { ShowAge: true } && !task.IsCompleted)
        {
            var days = task.DaysInColumn(plan.Now);
            var stale = CardAge.IsStale(days, task.ColumnAgeLimitDays);
            pills.Add(new CardPill(CardAge.Text(days), stale ? "Warn" : "Neutral",
                stale ? $"In this column longer than its age limit of {task.ColumnAgeLimitDays!.Value.Plural("day")}" : "Time in this column"));
        }

        return pills;
    }

    /// <summary>Directions… on a task with a site (Q66), for every account that sees the card.</summary>
    private static IEnumerable<CardMenuItem> DirectionsItem(CalendarTask task, TaskCardPlan plan)
    {
        if (task.WorkSiteId is not null && plan.Directions is { } directions) yield return new CardMenuItem("Directions…", directions, LucideIconKind.Navigation);
    }

    private static IReadOnlyList<CardMenuItem> MenuItems(CalendarTask task, TaskCardPlan plan)
    {
        var items = new List<CardMenuItem>
        {
            new("Duplicate", plan.Duplicate, LucideIconKind.Copy, "Ctrl+D"),
        };
        if (task.IsScheduled) items.Add(new CardMenuItem("Copy to Next Week", plan.CopyToNextWeek, LucideIconKind.CalendarPlus));
        items.Add(task.IsBlocked
            ? new CardMenuItem("Clear Blocked", plan.ClearBlocked, LucideIconKind.CircleCheck)
            : new CardMenuItem("Mark Blocked…", plan.MarkBlocked, LucideIconKind.Ban));
        return items;
    }

    /// <summary>The kind's own action (BRD-04): Start Survey for a visit with a site, Start Test for a retest or a test due with a unit.</summary>
    public static string? WorkText(CalendarTask task) => task.IsCompleted ? null : task.Kind switch
    {
        TaskKind.Visit when task.WorkSiteId is not null => "Start Survey",
        TaskKind.Retest or TaskKind.TestDue when task.UnitId is not null && task.UnitSiteId is not null => "Start Test",
        _ => null
    };

    /// <summary>One column per column type, whatever each board calls its columns; a column's <c>Tag</c> is its type.</summary>
    public static IEnumerable<BoardColumnViewModel> ByType(IReadOnlyList<CalendarTask> tasks, Func<CalendarTask, BoardCardViewModel> card) =>
        BoardRules.Types.Select(type =>
        {
            var cards = tasks.Where(t => t.ColumnType == type).ToList();
            var column = new BoardColumnViewModel($"type:{type}", BoardRules.TypeText(type))
            {
                Tag = type,
                CountText = cards.Count.ToString(CultureInfo.CurrentCulture),
            };
            column.Cards.ReplaceAll(cards.Select(card));
            return column;
        });

    /// <summary>
    /// The stored column a drop on <paramref name="column"/> means for <paramref name="task"/>: the column itself, or
    /// for a type column the first column of that type on the task's own board. 0 when that board has none.
    /// </summary>
    public static int TargetColumnId(BoardColumnViewModel column, CalendarTask task, IReadOnlyList<TaskBoard> boards) => column.Tag switch
    {
        TaskBoardColumn target => target.Id,
        BoardColumnType type => boards.FirstOrDefault(b => b.Id == task.BoardId)?.FirstOf(type)?.Id ?? 0,
        _ => 0
    };
}

/// <summary>
/// What the Boards page gives <see cref="TaskCards.Create"/> for the planning parts of a card: each board's labels, the clock,
/// the view options (card age, hours) and the commands of the card's own menu items (each run with the card).
/// </summary>
public sealed record TaskCardPlan(Func<int?, IReadOnlyList<TagDefinition>> LabelsOf, DateTime Now, bool ShowAge, bool ShowHours,
    ICommand Duplicate, ICommand CopyToNextWeek, ICommand MarkBlocked, ICommand ClearBlocked, ICommand? Directions = null);
