using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Notifications;

/// <summary>
/// What the notification centre is built from, read with the Dashboard's own queries (its Needs attention worklist): the test
/// schedule, the test equipment calibrations due, the open follow-ups, the site documents expiring, the signed-in account's
/// tasks, the daily QC records out of limit in the last <see cref="QcDays"/> days, and the account's sync conflicts (the count the
/// sync status indicator already holds, filled in by the caller); and the account's client requests and conversations
/// (<see cref="MessageSources"/>, item 30).
/// </summary>
public sealed record NotificationSources(
    IReadOnlyList<DueItem> Schedule,
    IReadOnlyList<CalibrationDueItem> Calibrations,
    IReadOnlyList<TestIssue> FollowUps,
    IReadOnlyDictionary<int, Units> Units,
    IReadOnlyList<ExpiringSiteDocument> Documents,
    IReadOnlyList<CalendarTask> MyTasks,
    IReadOnlyList<QcFailedRecord> QcFailures,
    int SyncConflicts = 0,
    MessageSources? Mail = null,
    IReadOnlyList<Models.Records.RecordComment>? Mentions = null)
{
    /// <summary>Answers to the account's questions on CBT items (CBT.11): comments by others after its own, on the same item.</summary>
    public IReadOnlyList<Models.Records.RecordComment> CbtAnswers { get; init; } = Array.Empty<Models.Records.RecordComment>();

    /// <summary>Units that their sites marked down or back (Q76).</summary>
    public IReadOnlyCollection<UnitDownStatus> DownMarks { get; init; } = Array.Empty<UnitDownStatus>();

    /// <summary>What service engineers answered through a link and nobody has accepted or dismissed (Q91).</summary>
    public IReadOnlyList<EngineerAnswer> EngineerAnswers { get; init; } = Array.Empty<EngineerAnswer>();

    /// <summary>The colleagues the account covers for (Q16): what is theirs is marked, and their tasks and mentions are listed too.</summary>
    public Models.Planning.CoverSet Cover { get; init; } = Models.Planning.CoverSet.None;

    /// <summary>Comments that mention a covered colleague.</summary>
    public IReadOnlyList<ViewModels.Notifications.CoveredMention> CoveredMentions { get; init; } = Array.Empty<ViewModels.Notifications.CoveredMention>();

    /// <summary>The account's own reminders that are due now (Remind me, Q8).</summary>
    public IReadOnlyList<ReminderNotice> Reminders { get; init; } = Array.Empty<ReminderNotice>();

    /// <summary>Changes by others at the units and sites the account watches (Watch, Q22).</summary>
    public IReadOnlyList<WatchChange> Watched { get; init; } = Array.Empty<WatchChange>();

    /// <summary>Service agreements to renew (Q30), with the notice period of each one.</summary>
    public IReadOnlyList<Models.Money.ServiceAgreement> Agreements { get; init; } = Array.Empty<Models.Money.ServiceAgreement>();

    /// <summary>Daily QC checks missed three working days running or more (QC.03).</summary>
    public IReadOnlyList<QcMissedStreak> QcStreaks { get; init; } = Array.Empty<QcMissedStreak>();

    /// <summary>Last week's QC digest of each site with checks (QC.12).</summary>
    public IReadOnlyList<QcWeeklyDigest> QcDigests { get; init; } = Array.Empty<QcWeeklyDigest>();

    /// <summary>What the Compliance page wants looked at, as counts (QoL D4).</summary>
    public Models.Compliance.ComplianceAttention Compliance { get; init; } = Models.Compliance.ComplianceAttention.None;

    /// <summary>Lone-worker check-ins that ran out: the account's own, and those that name it as the buddy (B3.02).</summary>
    public IReadOnlyList<Models.LoneWorkerCheckIn> LoneWorkers { get; init; } = [];

    /// <summary>The account these sources were read for (the notice words differ for the person and for the buddy).</summary>
    public int ForUserId { get; init; }

    /// <summary>Visits and tasks moved here whose move lost against another computer's change (Q15).</summary>
    public IReadOnlyList<Sync.LostMove> LostMoves { get; init; } = Array.Empty<Sync.LostMove>();

    private static (DateTime Week, DateTime ReadAt, IReadOnlyList<QcWeeklyDigest> Digests)? _digestCache;

    /// <summary>Last week's digests, read at most every 15 minutes (the week is over, so they rarely change).</summary>
    private static IReadOnlyList<QcWeeklyDigest> LastWeekDigests(DateTime now)
    {
        var week = QcWeeklyDigest.LastWeek(now.Date);
        if (_digestCache is { } c && c.Week == week && now - c.ReadAt < TimeSpan.FromMinutes(15)) return c.Digests;
        var digests = QcWeeklyDigest.Read(week, now.Date);
        _digestCache = (week, now, digests);
        return digests;
    }

    /// <summary>Finished tasks waiting for an administrator's approval (the sidebar's Boards count, SHL.07); 0 for other accounts.</summary>
    public int TasksAwaitingApproval { get; init; }

    /// <summary>Daily QC records out of limit are listed for this many days, today included.</summary>
    public const int QcDays = 7;

    /// <summary>Comments that mention the account are listed for this many days (BRD.12).</summary>
    public const int MentionDays = 14;

    public static NotificationSources Empty { get; } = new(Array.Empty<DueItem>(), Array.Empty<CalibrationDueItem>(),
        Array.Empty<TestIssue>(), new Dictionary<int, Units>(), Array.Empty<ExpiringSiteDocument>(), Array.Empty<CalendarTask>(),
        Array.Empty<QcFailedRecord>());

    /// <summary>
    /// Runs <paramref name="read"/> through <paramref name="run"/> (the thread pool in the app); null (logged) when the database
    /// can't be read, so the notification centre keeps what it shows.
    /// </summary>
    public static async Task<NotificationSources?> TryReadAsync(Func<NotificationSources> read,
        Func<Func<NotificationSources>, Task<NotificationSources>> run)
    {
        try
        {
            return await run(read);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the notifications", e);
            return null;
        }
    }

    /// <summary>Reads everything for the account <paramref name="userId"/> at <paramref name="now"/> (any thread; throws on a database error).</summary>
    public static NotificationSources Read(int userId, DateTime now)
    {
        var today = now.Date;
        var units = EquipmentManager.GetUnits();
        var schedule = TestSchedule.GetSchedule(units, EquipmentManager.GetSites(), today);
        var cover = Models.Planning.WorkCoverStore.For(UserManager.GetUser(userId), today);
        return new NotificationSources(
            schedule,
            InstrumentManager.GetCalibrationsDue(today),
            TestIssues.Get(),
            units.Where(u => u.id is not null).ToDictionary(u => u.id!.Value),
            SiteDocumentManager.GetExpiring(today),
            CalendarTaskRepository.GetTasksAssignedTo(userId, now).Concat(CalendarTaskRepository.CoveredTasks(cover, now)).ToList(),
            QualityControl.DailyOutOfLimitSince(today.AddDays(1 - QcDays)),
            Mail: UserManager.GetUser(userId) is { } me ? MessageSources.Read(me) : null,
            Mentions: UserManager.GetUser(userId) is { } mentioned ? Models.Records.RecordComments.MentionsOf(mentioned, now.AddDays(-MentionDays))
                // TST.15: a comment pinned to a test shows the test's name, not its stored marker
                .Select(Models.Testing.TestComments.ForNotice).ToList() : null)
        {
            CbtAnswers = UserManager.GetUser(userId) is { } asker
                ? Models.Records.RecordComments.AnswersTo(asker, Models.Cbt.CbtLibrary.Entity, now.AddDays(-MentionDays))
                : Array.Empty<Models.Records.RecordComment>(),
            Cover = cover, CoveredMentions = ViewModels.Notifications.NotificationCover.Mentions(cover, userId, now.AddDays(-MentionDays)),
            DownMarks = UnitDownMarks.Current().Values,
            EngineerAnswers = Models.EngineerAnswers.Waiting(),
            LostMoves = Sync.LostMoves.For(UserManager.GetUser(userId)),
            Reminders = Models.Reminders.Notices(userId, now),
            Watched = Watches.Notices(UserManager.GetUser(userId), now),
            Agreements = Models.Money.ServiceAgreements.Renewing(today),
            QcStreaks = QcMissedStreaks.Read(today),
            QcDigests = LastWeekDigests(now),
            LoneWorkers = Models.LoneWorkerCheckIns.Overdue(userId, now.ToUniversalTime()),
            ForUserId = userId,
            Compliance = Models.Compliance.ComplianceAttention.Read(UserManager.GetUser(userId), EquipmentManager.GetSites().Select(s => s.SiteID).OfType<int>(), today),
            TasksAwaitingApproval = Permissions.Has(UserManager.GetUser(userId), Permission.ApproveTasks) ? CalendarTaskRepository.CountAwaitingApproval() : 0
        };
    }

    /// <summary>A client account's bell (item 30, D309): only its requests' decisions and its unread messages (any thread).</summary>
    public static NotificationSources ReadForClient(User client) => Empty with { Mail = MessageSources.Read(client) };
}
