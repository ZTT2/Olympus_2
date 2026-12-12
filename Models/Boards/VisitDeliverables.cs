using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Boards;

/// <summary>A test session as the visit deliverables read it (one row of <c>TestSessions</c> with its unit's site).</summary>
public sealed record DeliverableSession(int Id, int UnitId, int? SiteId, DateTime TestDate, string Status, DateTime? SignedDate, string? Physicist)
{
    public bool IsComplete => string.Equals(Status, TestSession.Complete, StringComparison.OrdinalIgnoreCase);
    public bool IsSigned => SignedDate is not null;
}

/// <summary>One stage of a visit's deliverables: what it says, its pill tone, who has it and when.</summary>
/// <param name="Tone">Ok (done), Warn (under way or waiting), Bad (returned), Neutral (not started).</param>
public sealed record DeliverableStage(string Name, string Status, string Tone, string Detail)
{
    public bool IsDone => Tone == "Ok";
}

/// <summary>One visit as a lane of deliverables: Tested, Draft report, Peer review, Signed, Sent to client.</summary>
public sealed record VisitDeliverableLane(int TaskId, string Title, string SiteName, DateTime Day, string Owner, IReadOnlyList<DeliverableStage> Stages)
{
    /// <summary>The first stage not done (the one to chase), or -1 when every stage is done.</summary>
    public int CurrentStage => Stages.Select((s, i) => (s, i)).FirstOrDefault(x => !x.s.IsDone, (null!, -1)).Item2;

    public bool IsFinished => CurrentStage < 0;

    public string DayText => Day.ToString("ddd d MMM", CultureInfo.CurrentCulture);
}

/// <summary>
/// Visit deliverables (BRD.18, Boards › Visit Deliverables tab): each Visit task as a lane of five stages, derived only from data the
/// app already keeps (nothing stored): the visit's units (<c>CalendarTaskUnits</c>, else the site's units tested on the visit days),
/// their test sessions from the visit day on (started = tested, Complete = draft report), peer review (<c>TestReviews</c>, D306),
/// signing (<c>TestSessions.SignedDate</c>) and sending (<c>ReportDeliveries</c>).
/// </summary>
public static class VisitDeliverables
{
    public static readonly string[] StageNames = ["Tested", "Draft report", "Peer review", "Signed", "Sent to client"];

    /// <summary>How long after the visit day a session still counts for the visit.</summary>
    public const int SessionWindowDays = 21;

    /// <summary>The sessions that count for a visit: for each unit, its first session on or after the visit day within the window.</summary>
    public static List<DeliverableSession> SessionsFor(CalendarTask visit, IReadOnlyList<DeliverableSession> sessions)
    {
        var first = visit.StartAt.Date;
        var last = first.AddDays(SessionWindowDays);
        var inWindow = sessions.Where(s => s.TestDate.Date >= first && s.TestDate.Date <= last).ToList();
        IEnumerable<DeliverableSession> candidates = visit.VisitUnitIds is { Count: > 0 } ids
            ? inWindow.Where(s => ids.Contains(s.UnitId))
            : inWindow.Where(s => s.SiteId is not null && s.SiteId == visit.WorkSiteId && s.TestDate.Date <= visit.EndAt.Date);
        return candidates.GroupBy(s => s.UnitId).Select(g => g.OrderBy(s => s.TestDate).ThenBy(s => s.Id).First()).ToList();
    }

    /// <summary>A visit's lane. <paramref name="reviews"/> holds each session's newest review row; <paramref name="sent"/> the deliveries.</summary>
    public static VisitDeliverableLane Lane(CalendarTask visit, IReadOnlyList<DeliverableSession> sessions,
        IReadOnlyDictionary<int, TestReview> reviews, IReadOnlyDictionary<int, ReportDelivery> sent, DateTime today)
    {
        var mine = SessionsFor(visit, sessions);
        var planned = visit.VisitUnitIds is { Count: > 0 } ids ? ids.Distinct().Count() : mine.Count;
        var owner = string.IsNullOrWhiteSpace(visit.AssignedUserName) ? "Not assigned" : visit.AssignedUserName;
        var testers = string.Join(", ", mine.Select(s => s.Physicist).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase));
        var stages = new List<DeliverableStage>();

        // Tested: units with a session started.
        stages.Add(planned == 0
            ? new DeliverableStage(StageNames[0], "No units", "Neutral", visit.StartAt.Date > today ? "Planned" : "No units chosen or tested")
            : Count(StageNames[0], mine.Count, planned, Latest(mine.Select(s => (DateTime?)s.TestDate)), testers.Length > 0 ? testers : owner));

        // Draft report: sessions completed (the report can be drafted).
        var complete = mine.Where(s => s.IsComplete).ToList();
        stages.Add(mine.Count == 0 ? Waiting(StageNames[1])
            : Count(StageNames[1], complete.Count, mine.Count, null, testers.Length > 0 ? testers : owner));

        // Peer review: the newest review row of each completed session.
        stages.Add(Review(complete, reviews, today));

        // Signed.
        var signed = complete.Where(s => s.IsSigned).ToList();
        stages.Add(complete.Count == 0 ? Waiting(StageNames[3])
            : Count(StageNames[3], signed.Count, complete.Count, Latest(signed.Select(s => s.SignedDate)), testers.Length > 0 ? testers : owner));

        // Sent to client.
        var delivered = signed.Where(s => sent.ContainsKey(s.Id)).Select(s => sent[s.Id]).ToList();
        var acknowledged = delivered.Count(d => !d.IsAwaitingAcknowledgement);
        stages.Add(signed.Count == 0 ? Waiting(StageNames[4])
            : Count(StageNames[4], delivered.Count, signed.Count, Latest(delivered.Select(d => (DateTime?)d.SentDate)),
                delivered.Count == 0 ? owner : $"{acknowledged} of {delivered.Count} acknowledged"));

        var site = visit.SiteName ?? "(no site)";
        return new VisitDeliverableLane(visit.Id, visit.Name, site, visit.StartAt.Date, owner, stages);
    }

    private static DeliverableStage Waiting(string name) => new(name, "Not yet", "Neutral", string.Empty);

    private static DeliverableStage Count(string name, int done, int of, DateTime? when, string who)
    {
        var tone = done >= of && of > 0 ? "Ok" : done == 0 ? "Neutral" : "Warn";
        var detail = when is { } d ? $"{who} · {d.ToString("d MMM", CultureInfo.CurrentCulture)}" : who;
        return new DeliverableStage(name, $"{done}/{of}", tone, detail);
    }

    private static DeliverableStage Review(IReadOnlyList<DeliverableSession> complete, IReadOnlyDictionary<int, TestReview> reviews, DateTime today)
    {
        var name = StageNames[2];
        if (complete.Count == 0) return Waiting(name);
        var rows = complete.Select(s => (Session: s, Review: reviews.GetValueOrDefault(s.Id))).ToList();
        var approved = rows.Count(r => r.Review?.IsApproved == true);
        var returned = rows.Where(r => r.Review?.IsReturned == true).ToList();
        var waiting = rows.Where(r => r.Review?.IsRequested == true).ToList();
        // Signed without any review row: the review was not needed under the practice's rule.
        var notNeeded = rows.Count(r => r.Review is null && r.Session.IsSigned);
        if (returned.Count > 0)
            return new DeliverableStage(name, $"{returned.Count} returned", "Bad", Names(returned.Select(r => r.Review!.RequestedToName)));
        if (waiting.Count > 0)
        {
            var oldest = waiting.Min(r => r.Review!.RequestedDate);
            var days = Math.Max(0, (today.Date - oldest.Date).Days);
            return new DeliverableStage(name, $"{waiting.Count} waiting", "Warn", $"{Names(waiting.Select(r => r.Review!.RequestedToName))}, {days} d");
        }

        var done = approved + notNeeded;
        if (done >= complete.Count)
            return new DeliverableStage(name, approved == 0 ? "Not needed" : $"{approved}/{complete.Count}", "Ok",
                approved == 0 ? string.Empty : Names(rows.Where(r => r.Review?.IsApproved == true).Select(r => r.Review!.RequestedToName)));
        return new DeliverableStage(name, done == 0 ? "Not asked" : $"{done}/{complete.Count}", done == 0 ? "Neutral" : "Warn", string.Empty);
    }

    private static string Names(IEnumerable<string> names) =>
        string.Join(", ", names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.CurrentCultureIgnoreCase));

    private static DateTime? Latest(IEnumerable<DateTime?> dates) => dates.Where(d => d is not null).Max();

    // ------------------------------------------------------------------ reading

    /// <summary>The days back and ahead the tab shows visits for.</summary>
    public const int DaysBack = 60, DaysAhead = 14;

    /// <summary>The viewer's Visit tasks from <see cref="DaysBack"/> days ago to <see cref="DaysAhead"/> ahead, newest first, as lanes (any thread).</summary>
    public static List<VisitDeliverableLane> Read(User viewer, DateTime today)
    {
        var visits = CalendarTaskRepository.GetTasksInRange(today.AddDays(-DaysBack), today.AddDays(DaysAhead), viewer)
            .Where(t => t.Kind == TaskKind.Visit).OrderByDescending(t => t.StartAt).ThenByDescending(t => t.Id).ToList();
        if (visits.Count == 0) return new List<VisitDeliverableLane>();
        CalendarTaskRepository.FillVisitUnits(visits);
        var from = today.AddDays(-DaysBack).Date;
        var sessions = Db.Query("""
                                SELECT s.ID, s.UnitID, u.SiteID, s.TestDate, s.Status, s.SignedDate, s.Physicist
                                FROM TestSessions s LEFT JOIN Units u ON u.ID = s.UnitID
                                WHERE s.TestDate >= $from
                                """,
            r => new DeliverableSession(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2), r.Date(3) ?? DateTime.MinValue, r.Str(4) ?? string.Empty, r.Date(5), r.Str(6)),
            ("$from", from.ToIsoDay()));
        var counted = visits.SelectMany(v => SessionsFor(v, sessions)).Select(s => s.Id).Distinct().ToList();
        var reviews = new Dictionary<int, TestReview>();
        foreach (var id in counted)
            if (TestReviews.ForSession(id) is { Count: > 0 } rows) reviews[id] = rows[0];
        var sent = ReportDeliveries.All();
        return visits.Select(v => Lane(v, sessions, reviews, sent, today)).ToList();
    }
}
