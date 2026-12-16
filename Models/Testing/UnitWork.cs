using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Where the work on a unit's test stands: the due state, refined by work that is under way. Derived from
/// what is already stored (calendar tasks and test sessions); nothing sets it by hand.
/// </summary>
public enum WorkState
{
    /// <summary>The unit's interval is "not scheduled".</summary>
    NotScheduled,

    /// <summary>Tested and not due soon.</summary>
    Done,
    DueSoon,

    /// <summary>Overdue, or never tested.</summary>
    Overdue,

    /// <summary>In progress: the calendar has an open "Test due" task for the unit.</summary>
    Scheduled,

    /// <summary>In progress: the unit has a Draft test session.</summary>
    BeingTested,

    /// <summary>In progress: the unit's latest test session is Complete and not signed yet.</summary>
    ReportBeingFinalized,

    /// <summary>The unit's latest signed test session failed and no retest of it exists yet.</summary>
    AwaitingRetest,

    /// <summary>The unit has an open service call in its service log.</summary>
    AwaitingService,

    /// <summary>The report of the unit's latest signed test session was sent and the site has not acknowledged it.</summary>
    ReportSent
}

/// <summary>What test sessions say about the work on one unit.</summary>
public readonly record struct SessionProgress(
    bool HasDraft,
    bool LatestIsCompleteUnsigned,
    bool LatestSignedFailedWithoutRetest = false,
    bool LatestSignedReportSentNotAcknowledged = false);

/// <summary>Works out each unit's <see cref="WorkState"/>.</summary>
public static class UnitWork
{
    /// <summary>The work states in the order they are listed and charted.</summary>
    public static readonly IReadOnlyList<WorkState> Order = new[]
    {
        WorkState.Done, WorkState.ReportSent, WorkState.DueSoon, WorkState.Overdue, WorkState.AwaitingService,
        WorkState.AwaitingRetest, WorkState.Scheduled, WorkState.BeingTested, WorkState.ReportBeingFinalized, WorkState.NotScheduled
    };

    /// <summary>
    /// The work state, the first that applies: Being tested (a Draft session), Report being finalized (a Complete
    /// session waiting for its signature), Awaiting service (an open service call), Awaiting retest (a failed signed
    /// session without a retest and no calendar task; with one the retest is booked: Scheduled), Scheduled (a calendar task), Report sent (sent, not acknowledged); otherwise the due state.
    /// </summary>
    public static WorkState Of(DueState due, SessionProgress sessions, bool hasOpenTask, bool hasOpenServiceCall = false)
    {
        if (sessions.HasDraft) return WorkState.BeingTested;
        if (sessions.LatestIsCompleteUnsigned) return WorkState.ReportBeingFinalized;
        if (hasOpenServiceCall) return WorkState.AwaitingService;
        // A booked retest (an open calendar task, as Book retest adds after the service call closes) is Scheduled.
        if (sessions.LatestSignedFailedWithoutRetest) return hasOpenTask ? WorkState.Scheduled : WorkState.AwaitingRetest;
        if (hasOpenTask) return WorkState.Scheduled;
        if (sessions.LatestSignedReportSentNotAcknowledged) return WorkState.ReportSent;
        return due switch
        {
            // Retired units are left out of the work views; a unit out of service has no test to do until it is back (Q76).
            DueState.NotScheduled or DueState.Retired or DueState.Paused => WorkState.NotScheduled,
            DueState.NeverTested or DueState.Overdue => WorkState.Overdue,
            DueState.DueSoon => WorkState.DueSoon,
            _ => WorkState.Done
        };
    }

    public static bool IsInProgress(WorkState state) =>
        state is WorkState.Scheduled or WorkState.BeingTested or WorkState.ReportBeingFinalized;

    public static string Text(WorkState state) => state switch
    {
        WorkState.NotScheduled => "Not scheduled",
        WorkState.Done => "Done",
        WorkState.DueSoon => "Due soon",
        WorkState.Overdue => "Overdue",
        WorkState.Scheduled => "Scheduled",
        WorkState.BeingTested => "Being tested",
        WorkState.AwaitingRetest => "Awaiting retest",
        WorkState.AwaitingService => "Awaiting service",
        WorkState.ReportSent => "Report sent",
        _ => "Report being finalized"
    };

    /// <summary>The work state of every unit of <paramref name="schedule"/> (read from the database).</summary>
    public static Dictionary<int, WorkState> For(IReadOnlyList<DueItem> schedule)
    {
        var sessions = SessionProgressByUnit();
        var tasks = OpenTaskNames();
        var linked = CalendarTaskRepository.OpenTaskUnitIds();
        var service = ServiceCalls.OpenUnitIds();
        var result = new Dictionary<int, WorkState>();
        foreach (var item in schedule)
        {
            if (item.Unit.id is not { } id) continue;
            sessions.TryGetValue(id, out var progress);
            result[id] = Of(item.State, progress, linked.Contains(id) || tasks.Contains(item.TaskName), service.Contains(id));
        }
        return result;
    }

    /// <summary>
    /// Per unit: whether it has a Draft session, whether its latest session is Complete and unsigned, and whether its
    /// latest signed session failed with no session naming it in <c>RetestOfSessionID</c>.
    /// </summary>
    public static Dictionary<int, SessionProgress> SessionProgressByUnit()
    {
        var rows = Db.Query(
            "SELECT ID, UnitID, Status, SignedDate, OverallResult, RetestOfSessionID FROM TestSessions WHERE Status <> 'Imported' ORDER BY UnitID, TestDate DESC, ID DESC",
            r => (Id: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0, Status: r.Str(2), Signed: r.Str(3), Result: r.Str(4), RetestOf: r.Int(5)));
        var retested = rows.Where(r => r.RetestOf is not null).Select(r => r.RetestOf!.Value).ToHashSet();
        var deliveries = ReportDeliveries.All();
        var result = new Dictionary<int, SessionProgress>();
        foreach (var unit in rows.GroupBy(r => r.Unit))
        {
            var latest = unit.First();
            var latestSigned = unit.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.Signed));
            result[unit.Key] = new SessionProgress(
                HasDraft: unit.Any(s => string.Equals(s.Status, TestSession.Draft, StringComparison.OrdinalIgnoreCase)),
                LatestIsCompleteUnsigned: string.Equals(latest.Status, TestSession.Complete, StringComparison.OrdinalIgnoreCase)
                                          && string.IsNullOrWhiteSpace(latest.Signed),
                LatestSignedFailedWithoutRetest: latestSigned.Id != 0
                                                 && string.Equals(latestSigned.Result, TestStatus.Fail, StringComparison.OrdinalIgnoreCase)
                                                 && !retested.Contains(latestSigned.Id),
                LatestSignedReportSentNotAcknowledged: latestSigned.Id != 0
                                                       && deliveries.TryGetValue(latestSigned.Id, out var delivery)
                                                       && delivery.IsAwaitingAcknowledgement);
        }
        return result;
    }

    /// <summary>The names of the calendar's open (not completed) tasks; empty when there is no calendar yet.</summary>
    public static HashSet<string> OpenTaskNames()
    {
        try
        {
            return Db.Query("SELECT Name FROM CalendarTasks WHERE IsCompleted = 0", r => r.Str(0) ?? string.Empty)
                .ToHashSet(StringComparer.Ordinal);
        }
        catch (SqliteException)
        {
            return new HashSet<string>(StringComparer.Ordinal);   // no calendar tables in this database yet
        }
    }
}
