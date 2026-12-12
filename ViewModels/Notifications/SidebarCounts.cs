using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>
/// The small counts beside sidebar entries (SHL.07), from the notification centre's read: Messages (unread messages routed to the
/// account), Follow-ups (escalated follow-ups) and Boards (the account's tasks due, and for an administrator the finished tasks
/// waiting for approval). Settings › Start page › Show counts in the sidebar turns them off. Pure.
/// </summary>
public sealed record SidebarCounts(int Messages, int FollowUps, int TasksDue, int AwaitingApproval)
{
    public static SidebarCounts None { get; } = new(0, 0, 0, 0);

    /// <summary>The counts from the notification centre's items (every kind, before the account's Show in bell choices).</summary>
    public static SidebarCounts From(IEnumerable<NotificationItem> items, int awaitingApproval)
    {
        var list = items as IReadOnlyCollection<NotificationItem> ?? items.ToList();
        return new SidebarCounts(
            list.Where(i => i.Kind == NotificationKind.Message).Sum(i => i.Count),
            list.Count(i => i.Kind == NotificationKind.FollowUp),
            list.Count(i => i.Kind == NotificationKind.Task),
            awaitingApproval);
    }

    public int Boards => TasksDue + AwaitingApproval;

    public bool HasMessages => Messages > 0;
    public bool HasFollowUps => FollowUps > 0;
    public bool HasBoards => Boards > 0;

    public string MessagesText => Badge(Messages);
    public string FollowUpsText => Badge(FollowUps);
    public string BoardsText => Badge(Boards);

    public string MessagesTip => HasMessages ? $"Messages: {Messages} unread" : "Messages";
    public string FollowUpsTip => HasFollowUps ? $"Follow-ups: {FollowUps} escalated" : "Follow-ups";

    public string BoardsTip => !HasBoards ? "Boards"
        : "Boards: " + string.Join(", ", new[]
        {
            TasksDue > 0 ? $"{TasksDue} of your tasks due" : null,
            AwaitingApproval > 0 ? $"{AwaitingApproval} awaiting approval" : null
        }.Where(p => p is not null));

    /// <summary>"3", or "99+" above 99.</summary>
    public static string Badge(int count) => count > 99 ? "99+" : count.ToString(CultureInfo.CurrentCulture);
}
