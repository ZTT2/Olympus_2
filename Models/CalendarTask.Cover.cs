using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Planning;

namespace Olympus_2.Models;

public partial class CalendarTask
{
    /// <summary>"Cover for Dana Reyes" on a task listed for the person who covers (Q16); null on one's own. Worked out when read, never stored.</summary>
    public string? CoverMark { get; set; }
}

// Cover for a colleague (Q16): the colleague's open tasks beside one's own, marked. Nothing about who may change a task is different.
public static partial class CalendarTaskRepository
{
    /// <summary>The tasks assigned to the account and, marked, those of the colleagues it covers for today.</summary>
    public static List<CalendarTask> GetMyAndCoveredTasks(User user, DateTime now)
    {
        var tasks = GetTasksAssignedTo(user.UserId ?? -1, now);
        tasks.AddRange(CoveredTasks(WorkCoverStore.For(user, now), now));
        return tasks;
    }

    /// <summary>The visits, retests and tests due of one person that touch the days, the completed ones too (the wrap-up card, Q63).</summary>
    public static List<CalendarTask> SiteWorkOf(int userId, DateTime first, DateTime last) =>
        QueryTasks("WHERE t.AssignedUserID = $user AND t.IsScheduled = 1 AND t.StartAt < $end AND t.EndAt > $start ORDER BY t.StartAt, t.ID",
            ("$user", userId), ("$start", Iso(first.Date)), ("$end", Iso(last.Date.AddDays(1)))).Where(t => Booking.IsSiteWorkTask(t.Kind, t.Name)).ToList();

    /// <summary>The open tasks of the covered colleagues, each with its <see cref="CalendarTask.CoverMark"/>.</summary>
    public static IEnumerable<CalendarTask> CoveredTasks(CoverSet cover, DateTime now) => cover.UserIds.SelectMany(id =>
    {
        var tasks = GetTasksAssignedTo(id, now).Where(t => !t.IsCompleted).ToList();
        foreach (var task in tasks) task.CoverMark = cover.MarkFor(id);
        return tasks;
    });
}
