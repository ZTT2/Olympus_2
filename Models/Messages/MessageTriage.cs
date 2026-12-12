using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Messages;

/// <summary>A row that waits for the practice's answer, with its urgency (MSG.06).</summary>
/// <param name="Score">Higher is more urgent: working days waited, a critical follow-up, a mammography unit, past the answer time.</param>
/// <param name="TimerText">How long the site has waited: "4 h" today, else "3 d" (working days).</param>
/// <param name="Tone">Ok inside the answer time, Warn on its last day, Bad past it.</param>
/// <param name="Reasons">Why it ranks high: "Critical follow-up", "Mammography", "Past the answer time".</param>
public sealed record TriageItem(ConversationEntry Entry, int Score, int WorkingDaysWaited, string TimerText, string Tone, IReadOnlyList<string> Reasons)
{
    public string ReasonText => string.Join(" · ", Reasons);
}

/// <summary>
/// The Needs reply view of the Messages page (MSG.06), pure: the rows where the site waits for the practice (its last message
/// is unanswered, or an open request nobody answered), most urgent first. A critical follow-up and a mammography unit rank first
/// at the same wait; a row past the practice's answer time ranks above one inside it.
/// </summary>
public static class MessageTriage
{
    public const int CriticalWeight = 30, MammographyWeight = 20, OverdueWeight = 15, DayWeight = 10;

    /// <param name="modalityOf">The modality of a unit by its ID (null when unknown).</param>
    public static IReadOnlyList<TriageItem> Rank(IEnumerable<ConversationEntry> entries, Func<int, string?> modalityOf, int answerDays, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(modalityOf);
        var items = new List<TriageItem>();
        foreach (var entry in entries)
        {
            if (entry.WaitingSince is not { } since) continue;
            var days = ConversationList.WorkingDaysBetween(since, now);
            var reasons = new List<string>();
            var score = days * DayWeight;
            if (entry.Issue?.Severity == TestIssues.Critical)
            {
                score += CriticalWeight;
                reasons.Add("Critical follow-up");
            }
            if (UnitOf(entry) is { } unitId && modalityOf(unitId) == ModalityGroup.Mammography)
            {
                score += MammographyWeight;
                reasons.Add("Mammography");
            }
            if (days > answerDays)
            {
                score += OverdueWeight;
                reasons.Add("Past the answer time");
            }
            var tone = days > answerDays ? "Bad" : days == answerDays ? "Warn" : "Ok";
            items.Add(new TriageItem(entry, score, days, TimerText(since, now), tone, reasons));
        }
        return items.OrderByDescending(i => i.Score).ThenBy(i => i.Entry.WaitingSince).ThenBy(i => i.Entry.Key, StringComparer.Ordinal).ToList();
    }

    /// <summary>The unit the row is about: its request's or follow-up's unit, else the unit card of its newest message that has one.</summary>
    public static int? UnitOf(ConversationEntry entry) =>
        entry.Request?.UnitId ?? entry.Issue?.UnitId ?? entry.Messages.LastOrDefault(m => m.UnitId is not null)?.UnitId;

    /// <summary>"4 h" when the wait started today (at least 1 h), else the working days ("3 d"; "0 d" over a weekend).</summary>
    public static string TimerText(DateTime since, DateTime now)
    {
        if (since.Date == now.Date) return Math.Max(1, (int)(now - since).TotalHours).ToString(CultureInfo.CurrentCulture) + " h";
        return ConversationList.WorkingDaysBetween(since, now).ToString(CultureInfo.CurrentCulture) + " d";
    }
}
