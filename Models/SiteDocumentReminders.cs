using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Boards;

namespace Olympus_2.Models;

/// <summary>
/// Add Expiry Reminders (glossary: expiry reminder, SWS.13): one calendar task per site document that expires within
/// <see cref="SiteDocumentExpiry.ExpiresSoonDays"/> days (or has expired), on the day <see cref="LeadDays"/> before it expires (today
/// when that day has passed), so the dashboard calendar shows it. A document that already has its reminder task gets no second one.
/// </summary>
public static class SiteDocumentReminders
{
    /// <summary>How many days before the expiry the reminder falls.</summary>
    public const int LeadDays = 30;

    /// <summary>The documents a reminder is offered for: an expiry date that is past or within the warning window.</summary>
    public static IReadOnlyList<SiteDocument> Due(IEnumerable<SiteDocument> documents, DateTime today) =>
        documents.Where(d => d.ExpiryDate is not null && SiteDocumentExpiry.NeedsAttention(d.ExpiryDate, today))
            .OrderBy(d => d.ExpiryDate).ToList();

    /// <summary>"Renew: Registration certificate (North Clinic)".</summary>
    public static string TaskName(SiteDocument document, string? siteName) =>
        $"Renew: {document.Title.TextOr(document.DocumentType)}{(string.IsNullOrWhiteSpace(siteName) ? "" : $" ({siteName.Trim()})")}";

    /// <summary>The reminder's day: <see cref="LeadDays"/> before the expiry, never before today.</summary>
    public static DateTime ReminderDay(DateTime expiry, DateTime today)
    {
        var day = expiry.Date.AddDays(-LeadDays);
        return day < today.Date ? today.Date : day;
    }

    /// <summary>Adds the missing reminders, assigned to <paramref name="actor"/>; returns how many were added.</summary>
    public static int Add(IEnumerable<SiteDocument> documents, string? siteName, DateTime today, User actor)
    {
        ClientAccess.EnsureCanEdit();
        CalendarTaskRepository.EnsureTables();
        var added = 0;
        foreach (var document in Due(documents, today))
        {
            var name = TaskName(document, siteName);
            using (var connection = Db.Open())
                if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM CalendarTasks WHERE Name = $n AND IsCompleted = 0", ("$n", name)) > 0) continue;
            var day = ReminderDay(document.ExpiryDate!.Value, today);
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = name,
                Description = $"{document.DocumentType} expires {document.ExpiryDate.Value.ToIsoDay()}. Get the renewed document and add it on the site's Documents tab.",
                StartAt = day,
                EndAt = day.AddDays(1),
                AssignedUserId = actor.UserId ?? 0,
                AssignedUserName = actor.DisplayName,
                SiteId = document.SiteId,
                Kind = TaskKind.Task
            }, Enumerable.Empty<TaskAttachment>(), Enumerable.Empty<int>(), actor);
            added++;
        }

        return added;
    }
}
