using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;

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
        bool notSynced = false, ICommand? workspace = null, ICommand? work = null)
    {
        var hasSite = task.WorkSiteId is not null;
        var workText = WorkText(task);
        var detail = string.Join(" · ", new[] { showBoard ? $"{task.BoardName}: {task.ColumnName}" : null, showLink ? task.LinkText : null }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        var (flag, kind) = task.IsFinished ? ("Approved", BoardFlagKind.Pass)
            : task.IsAwaitingApproval ? ("Awaiting approval", BoardFlagKind.Warning)
            : task.IsOverdue ? ("Overdue", BoardFlagKind.Fail)
            : ((string?)null, BoardFlagKind.Neutral);
        var canApprove = approve is not null && user.IsAdministrator && task.IsAwaitingApproval;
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
        };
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
