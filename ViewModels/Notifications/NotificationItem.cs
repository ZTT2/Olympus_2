using System;
using System.Collections.Generic;
using Olympus_2.Data;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>The kinds of notification; each is one group of the notification centre, in this order.</summary>
public enum NotificationKind
{
    /// <summary>
    /// Client requests (D309): for staff, each request nobody has acknowledged yet; for a client account, each of its sites' requests
    /// the practice acknowledged, scheduled or declined.
    /// </summary>
    ClientRequest,

    /// <summary>Units that their site marked down or back in use, until staff answer (Q76).</summary>
    UnitDown,

    /// <summary>A service engineer's answer through an expiring link, until staff accept or dismiss it (Q91).</summary>
    EngineerAnswer,

    /// <summary>Conversations with messages the account has not read (Messages page, item 30).</summary>
    Message,

    /// <summary>Conversations where the site has waited for the practice longer than the practice's answer time (staff, option 11).</summary>
    MessageWaiting,

    /// <summary>Comments on a record (a board task) that mention the signed-in account (shared block #2, BRD.12).</summary>
    Mention,

    /// <summary>Units past their test due date, or never tested.</summary>
    UnitOverdue,

    /// <summary>Units due within <see cref="NotificationBuilder.UnitDueDays"/> days.</summary>
    UnitDueThisWeek,

    /// <summary>Test equipment whose calibration has expired, is due soon or is not recorded.</summary>
    Calibration,

    /// <summary>Open follow-ups escalated (<see cref="Models.Testing.FollowUpEscalation"/>).</summary>
    FollowUp,

    /// <summary>Site documents expired or expiring soon.</summary>
    SiteDocument,

    /// <summary>Service agreements whose notice period has started, or that ended in the last month (Q30).</summary>
    AgreementRenewal,

    /// <summary>The signed-in account's calendar tasks due today or overdue.</summary>
    Task,

    /// <summary>The account's own reminders that are due (Remind me, Q8).</summary>
    Reminder,

    /// <summary>Changes by others at a unit or site the account watches (Watch, Q22).</summary>
    Watch,

    /// <summary>Daily QC records out of limit in the last seven days.</summary>
    QcOutOfLimit,

    /// <summary>Daily QC checks missed three working days running or more (QC.03).</summary>
    QcMissedStreak,

    /// <summary>The weekly QC digest of each site, ready to print (QC.12).</summary>
    QcWeeklyDigest,

    /// <summary>The Compliance page has credentials, aprons, notices or badge results to look at: one notification, counts only (QoL D4).</summary>
    Compliance,

    /// <summary>A lone-worker check-in ran out: the account's own (check out), or a buddy's (try to reach them) (B3.02).</summary>
    LoneWorker,

    /// <summary>The signed-in account's sync conflicts (one notification for all of them).</summary>
    SyncConflict
}

/// <summary>
/// One notification: what it is about, the texts the row shows, when it happened or is due (newest first in its group), where
/// Open goes (null for sync conflicts: Open shows the sync status flyout), and the key its read state is kept under. The key
/// names the situation too (the due date, the escalation, the conflict count), so the same thing in a new situation is unread
/// again.
/// </summary>
public sealed record NotificationItem(NotificationKind Kind, string Key, string Title, string Detail, string StateText, bool IsFail,
    DateTime When, DashboardDestination? Destination, int Count = 1)
{
    /// <summary>The group heading of a kind.</summary>
    public static string GroupTitle(NotificationKind kind) => kind switch
    {
        NotificationKind.ClientRequest => "Client requests",
        NotificationKind.UnitDown => "Units down or back",
        NotificationKind.EngineerAnswer => "Service engineers' answers",
        NotificationKind.Message => "New messages",
        NotificationKind.MessageWaiting => "Waiting too long",
        NotificationKind.Mention => "Mentions",
        NotificationKind.UnitOverdue => "Overdue for testing",
        NotificationKind.UnitDueThisWeek => "Due this week",
        NotificationKind.Calibration => "Test equipment calibration",
        NotificationKind.FollowUp => "Escalated follow-ups",
        NotificationKind.SiteDocument => "Site documents",
        NotificationKind.AgreementRenewal => "Agreements to renew",
        NotificationKind.Task => "My tasks due",
        NotificationKind.Reminder => "Reminders",
        NotificationKind.Watch => "Watched units and sites",
        NotificationKind.QcOutOfLimit => "QC out of limit",
        NotificationKind.QcMissedStreak => "QC missed days running",
        NotificationKind.QcWeeklyDigest => "Weekly QC digest",
        NotificationKind.Compliance => "Compliance",
        NotificationKind.LoneWorker => "Lone-worker check-ins",
        _ => "Sync conflicts"
    };

    /// <summary>The page Open goes to, for its tooltip.</summary>
    public string OpenTip => Destination?.Page switch
    {
        ApplicationPageNames.EquipmentManager => "Open the unit in the Equipment Manager",
        ApplicationPageNames.TestEquipment => "Open the Test Equipment page",
        ApplicationPageNames.FollowUps => "Open the Follow-ups page",
        ApplicationPageNames.SiteWorkspace => "Open in Site Workspace (Enter)",
        ApplicationPageNames.Dashboard => "Open the Dashboard's schedule",
        ApplicationPageNames.QualityControl => "Open the QC page",
        ApplicationPageNames.Messages => "Open the conversation on the Messages page",
        ApplicationPageNames.ServiceAgreements => "Open the agreement",
        _ => Destination is null ? "Show the sync status and its conflicts" : "Open the record"
    };
}

/// <summary>A notification as the flyout shows it: unread ones are marked.</summary>
public sealed record NotificationRow(NotificationItem Item, bool IsUnread, Action<NotificationRow, SnoozeUntil>? Snoozer = null)
{
    public string Title => Item.Title;
    public string Detail => Item.Detail;
    public string StateText => Item.StateText;
    public bool IsFail => Item.IsFail;
    public bool IsWarning => !Item.IsFail;
    public string OpenTip => Item.OpenTip;

    /// <summary>Snooze until the start of the next work day (Q9).</summary>
    public System.Windows.Input.ICommand SnoozeTomorrowCommand => new CommunityToolkit.Mvvm.Input.RelayCommand(() => Snoozer?.Invoke(this, SnoozeUntil.Tomorrow));

    /// <summary>Snooze until Monday 08:00 (Q9).</summary>
    public System.Windows.Input.ICommand SnoozeMondayCommand => new CommunityToolkit.Mvvm.Input.RelayCommand(() => Snoozer?.Invoke(this, SnoozeUntil.Monday));

    /// <summary>Snooze until the notice changes (Q9).</summary>
    public System.Windows.Input.ICommand SnoozeChangesCommand => new CommunityToolkit.Mvvm.Input.RelayCommand(() => Snoozer?.Invoke(this, SnoozeUntil.Changes));

    /// <summary>The S5 pill's tone (DSH-18): Bad for a failure or overdue, Warn otherwise.</summary>
    public string Tone => Item.IsFail ? "Bad" : "Warn";

    /// <summary>The row's verb: "Open in Site Workspace" for a record of the hub (DSH-18), else "Open".</summary>
    public string OpenText => Item.Destination?.Page == ApplicationPageNames.SiteWorkspace ? "Open in Site Workspace" : "Open";

    /// <summary>Screen-reader name, e.g. "Unread: GE Optima CT660, Overdue".</summary>
    public string AccessibleName => $"{(IsUnread ? "Unread: " : "")}{Title}, {StateText}";
}

/// <summary>A titled group of the notification centre, e.g. "Due this week (3)".</summary>
public sealed record NotificationGroup(NotificationKind Kind, IReadOnlyList<NotificationRow> Rows)
{
    public string Header => $"{NotificationItem.GroupTitle(Kind)} ({Rows.Count})";
}

/// <summary>A snoozed notice as the "Snoozed" list shows it, with when it comes back (Q9) and Wake.</summary>
public sealed record SnoozedRow(NotificationItem Item, string UntilText, Action<NotificationItem>? Waker = null)
{
    public string Title => Item.Title;
    public string Detail => Item.Detail;

    /// <summary>Wake: the notice returns to the bell now.</summary>
    public System.Windows.Input.ICommand WakeCommand => new CommunityToolkit.Mvvm.Input.RelayCommand(() => Waker?.Invoke(Item));
}
