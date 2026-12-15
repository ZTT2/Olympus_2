using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>
/// The bell's request and message notifications (item 30, options 1 and 11, D309), pure. Staff: each request nobody has
/// acknowledged yet, each conversation with site messages they have not read, and each conversation where the site has waited
/// longer than the practice's answer time; all only for the rows routed to them (assignee, else the site's primary physicist,
/// else every physicist). A client account: each of its requests the practice acknowledged, scheduled or declined in the last
/// <see cref="ClientDecisionDays"/> days, and each conversation with messages it has not read. Open goes to the row on the
/// Messages page.
/// </summary>
public static class MessageNotifications
{
    /// <summary>A client sees a decision on its request in the bell for this many days.</summary>
    public const int ClientDecisionDays = 30;

    public static IEnumerable<NotificationItem> Build(MessageSources sources, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var entries = sources.Entries();
        var marks = sources.MarksOrEmpty;
        foreach (var entry in entries)
        {
            // A muted row (MSG.13) stops its message and waiting notices until a new request or follow-up step appears.
            var silenced = marks.Silences(entry);
            var routed = sources.IsForMe(entry);
            var site = sources.SiteName(entry.SiteId);
            var cover = sources.IsClient ? null : sources.CoverMarkOf(entry);   // Q16
            var detail = NotificationCover.Mark(Detail(sources, entry, site), cover);
            var destination = DashboardDestination.Conversation(entry.Key, entry.SiteId);

            if (entry.Request is { } request)
            {
                if (!sources.IsClient && routed && request.Status == ClientWrites.Open)
                    yield return new NotificationItem(NotificationKind.ClientRequest, $"request:{request.Id}:{request.Status}", request.Title, detail,
                        "Not acknowledged", false, request.CreatedDate, destination);
                if (sources.IsClient && request.Status is ClientWrites.Acknowledged or ClientWrites.Scheduled or ClientWrites.Declined or SiteReportWrites.Accepted
                    && (request.DecidedDate ?? request.AcknowledgedDate) is { } changed && changed.Date >= now.Date.AddDays(-ClientDecisionDays))
                    yield return new NotificationItem(NotificationKind.ClientRequest, $"request:{request.Id}:{request.Status}", request.Title, detail,
                        request.Status, request.Status == ClientWrites.Declined, changed, destination);
            }

            if (entry.IsUnread && routed && !silenced && entry.LastMessage is { } last)
            {
                var from = last.SentByName ?? (last.FromPractice ? "The practice" : site);
                yield return new NotificationItem(NotificationKind.Message, $"message:{entry.Key}:{last.Id}", entry.Title,
                    NotificationCover.Mark($"{from}: {Short(last.Body)}", cover), entry.UnreadCount == 1 ? "1 new" : $"{entry.UnreadCount} new", false, last.SentDate, destination,
                    entry.UnreadCount);
            }

            if (!sources.IsClient && routed && !silenced && entry.WaitingSince is { } since
                && ConversationList.WorkingDaysBetween(since, now) is var days && days > sources.AnswerDays)
                yield return new NotificationItem(NotificationKind.MessageWaiting, $"waiting:{entry.Key}:{since:yyyyMMddHHmm}", entry.Title, detail,
                    $"Waiting {days} working days", true, since, destination);
        }
    }

    /// <summary>"North Clinic · GE Optima CT660 · Preferred 2026-12-14": the site, the unit and the request's dates.</summary>
    private static string Detail(MessageSources sources, ConversationEntry entry, string site)
    {
        int? unitId = entry.Request?.UnitId ?? (entry.Issue is { } issue ? issue.UnitId : null);
        var unit = unitId is { } id && sources.Units.TryGetValue(id, out var u) ? ExportService.UnitLabel(u) : null;
        return string.Join(" · ", new[] { sources.IsClient ? null : site, unit, entry.Request?.PreferredText }.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 80 ? line : line[..77].TrimEnd() + "…";
    }
}
