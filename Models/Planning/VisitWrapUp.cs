using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Planning;

/// <summary>What a line of the wrap-up card is about; the order is the order on the card.</summary>
public enum WrapUpKind
{
    UnsignedTest,
    UnfiledPhoto,
    FollowUpNotTold,
    InstrumentOut,
    MileageMissing
}

/// <summary>One thing left to do after a visit day, with what its button needs to open the place where it is done.</summary>
public sealed record WrapUpLine(WrapUpKind Kind, string Title, string Detail, int? SiteId = null, int? UnitId = null, int? RecordId = null, bool IsDraft = false)
{
    public string KindText => Kind switch
    {
        WrapUpKind.UnsignedTest => IsDraft ? "Draft" : "Not signed",
        WrapUpKind.UnfiledPhoto => "Photo",
        WrapUpKind.FollowUpNotTold => "Not told",
        WrapUpKind.InstrumentOut => "Equipment",
        _ => "Mileage"
    };

    public string ActionText => Kind switch
    {
        WrapUpKind.UnsignedTest => IsDraft ? "Open Test" : "Sign Test",
        WrapUpKind.UnfiledPhoto => "File Photo",
        WrapUpKind.FollowUpNotTold => "Open Follow-up",
        WrapUpKind.InstrumentOut => "Open Equipment",
        _ => "Enter Mileage…"
    };

    public string Tone => Kind is WrapUpKind.UnsignedTest or WrapUpKind.FollowUpNotTold ? "Warn" : "Info";
    public string AccessibleName => $"{ActionText}: {Title}, {Detail}";
}

/// <summary>The card of one visit day: the sites visited and what is left.</summary>
public sealed record DayWrapUp(DateTime Day, IReadOnlyList<string> Sites, IReadOnlyList<WrapUpLine> Lines)
{
    /// <summary>"Today · Cedar Ridge, North Clinic".</summary>
    public string TitleText(DateTime today) =>
        (Day.Date == today.Date ? "Today" : Day.Date == today.Date.AddDays(-1) ? "Yesterday" : PlanningText.Day(Day)) + " · " + string.Join(", ", Sites);
}

/// <summary>
/// Wrap up the visit day (glossary: wrap-up card, Q63): for the latest visit day that has ended, what the account still has to do: its
/// tests of that day not signed, phone photos with no test, follow-ups found that day the site was not told about, instruments it still
/// has, and sites without visit travel. A visit day is a day with a visit, retest or test due of the account, or with a test it did.
/// Reads only; nothing is stored, so a line goes away when its work is done.
/// </summary>
public static class VisitWrapUp
{
    /// <summary>A visit day stays on the card for this many days after it.</summary>
    public const int DaysBack = 3;

    /// <summary>A day without times of day (all-day visits, or tests without a visit) has ended from this hour.</summary>
    public const int AllDayEndsAt = 15;

    private sealed record Session(int Id, int UnitId, int? SiteId, string Unit, DateTime Day, string Status, bool IsSigned);

    /// <summary>The card for the latest ended visit day that still has something to do, or null.</summary>
    public static DayWrapUp? Read(User user, DateTime now)
    {
        if (user.UserId is not { } me || !user.CanUsePhysicistApplications) return null;
        var first = now.Date.AddDays(-DaysBack);
        var tasks = CalendarTaskRepository.SiteWorkOf(me, first, now.Date).Where(t => t.WorkSiteId is not null).ToList();
        var sessions = Sessions(user.DisplayName, first, now.Date);
        for (var day = now.Date; day >= first; day = day.AddDays(-1))
        {
            var ofDay = tasks.Where(t => t.StartAt < day.AddDays(1) && t.EndAt > day).ToList();
            var tested = sessions.Where(s => s.Day == day).ToList();
            if (ofDay.Count == 0 && tested.Count == 0 || !HasEnded(ofDay, day, now)) continue;
            var lines = Lines(user, day, ofDay, tested, now);
            if (lines.Count > 0) return new DayWrapUp(day, SiteNames(ofDay, tested), lines);
        }

        return null;
    }

    /// <summary>A past day has ended. Today has when every visit is done or past its end; an all-day visit ends at <see cref="AllDayEndsAt"/>.</summary>
    internal static bool HasEnded(IReadOnlyList<CalendarTask> visits, DateTime day, DateTime now)
    {
        if (day.Date < now.Date) return true;
        var open = visits.Where(t => !t.IsCompleted).ToList();
        if (visits.Count > 0 && open.Count == 0) return true;
        var ends = open.Where(t => !Booking.IsWholeDays(t.StartAt, t.EndAt)).Select(t => t.EndAt).ToList();
        if (ends.Count > 0 && ends.Max() > now) return false;
        return ends.Count == open.Count && open.Count > 0 || now.Hour >= AllDayEndsAt;
    }

    private static IReadOnlyList<string> SiteNames(IEnumerable<CalendarTask> tasks, IEnumerable<Session> sessions)
    {
        var names = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name.TextOr("Site"));
        return SiteIds(tasks, sessions).Select(id => names.GetValueOrDefault(id, "Site")).ToList();
    }

    private static List<int> SiteIds(IEnumerable<CalendarTask> tasks, IEnumerable<Session> sessions) =>
        tasks.Select(t => t.WorkSiteId).Concat(sessions.Select(s => s.SiteId)).OfType<int>().Distinct().ToList();

    private static List<WrapUpLine> Lines(User user, DateTime day, IReadOnlyList<CalendarTask> tasks, IReadOnlyList<Session> sessions, DateTime now)
    {
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name.TextOr("Site"));
        string Site(int? id) => id is { } i ? sites.GetValueOrDefault(i, "Site") : "No site";
        var lines = sessions.Where(s => !s.IsSigned)
            .Select(s => new WrapUpLine(WrapUpKind.UnsignedTest, s.Unit, Site(s.SiteId), s.SiteId, s.UnitId, s.Id, s.Status != TestSession.Complete)).ToList();

        lines.AddRange(UnfiledPhotos(sessions.Select(s => s.Id).ToList()).Select(p => (Photos: p.Count, Session: sessions.First(s => s.Id == p.SessionId)))
            .Select(p => new WrapUpLine(WrapUpKind.UnfiledPhoto, $"{p.Photos.Plural("photo")} from the phone with no test", $"{p.Session.Unit} · {Site(p.Session.SiteId)}",
                p.Session.SiteId, p.Session.UnitId, p.Session.Id)));

        var mine = sessions.ToDictionary(s => s.Id);
        lines.AddRange(TestIssues.Get().Where(i => i.IsOpen && i.NotifiedDate is null && mine.ContainsKey(i.SessionId))
            .Select(i => new WrapUpLine(WrapUpKind.FollowUpNotTold, i.TestName, $"{mine[i.SessionId].Unit} · {Site(mine[i.SessionId].SiteId)}",
                mine[i.SessionId].SiteId, mine[i.SessionId].UnitId, i.Id)));

        var instruments = InstrumentManager.GetInstruments(includeRetired: true).Where(i => i.Id is not null).ToDictionary(i => i.Id!.Value, i => i.Name);
        lines.AddRange(InstrumentBookings.GetActive(now.Date)
            .Where(b => b.UserId == user.UserId && b.StartDate.Date <= day && (b.IsOpenCheckout || !b.IsCheckout && b.Covers(now.Date)))
            .DistinctBy(b => b.InstrumentId)
            .Select(b => new WrapUpLine(WrapUpKind.InstrumentOut, instruments.GetValueOrDefault(b.InstrumentId, "Instrument"),
                b.IsCheckout ? $"Checked out since {PlanningText.Day(b.StartDate)}" : $"Booked until {PlanningText.Day(b.EndDate ?? b.StartDate)}", RecordId: b.InstrumentId)));

        lines.AddRange(SiteIds(tasks, sessions).Where(id => VisitTravel.ForVisit(id, day) is not { } t || t.Miles is null && t.TravelMinutes is null)
            .Select(id => new WrapUpLine(WrapUpKind.MileageMissing, Site(id), $"No miles or travel time for {PlanningText.Day(day)}", id)));
        return lines;
    }

    private static List<Session> Sessions(string name, DateTime first, DateTime last) => string.IsNullOrWhiteSpace(name) ? new() : Db.Query($"""
        SELECT s.ID, s.UnitID, u.SiteID, u.Make, u.Model, u.Modality, s.TestDate, s.Status, s.SignedDate
        FROM TestSessions s JOIN Units u ON u.ID = s.UnitID
        WHERE TRIM(s.Physicist) = $name COLLATE NOCASE AND date(s.TestDate) >= $first AND date(s.TestDate) <= $last AND {LiveRecords.Unit("u")}
        ORDER BY s.TestDate, s.ID
        """,
        r => new Session(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2), Units.MakeModelLabel(new Units { Make = r.Str(3), Model = r.Str(4), Modality = r.Str(5) }),
            (r.Date(6) ?? DateTime.MinValue).Date, r.Str(7) ?? string.Empty, !string.IsNullOrEmpty(r.Str(8))),
        ("$name", name.Trim()), ("$first", first.ToIsoDay()), ("$last", last.ToIsoDay()));

    /// <summary>Phone photos saved to these test sessions with no test chosen, by session.</summary>
    private static List<(int SessionId, int Count)> UnfiledPhotos(IReadOnlyList<int> sessionIds) => sessionIds.Count == 0 ? new() : Db.Query($"""
        SELECT s.TestSessionID, COUNT(*) FROM ImageSeries s
        WHERE s.ScanSetting = $phone AND s.TestSessionID IN ({string.Join(",", sessionIds.Select(i => i.ToString(CultureInfo.InvariantCulture)))})
          AND NOT EXISTS (SELECT 1 FROM ImageSeriesTests t WHERE t.ImageSeriesID = s.ID)
        GROUP BY s.TestSessionID ORDER BY s.TestSessionID
        """, r => (r.Int(0) ?? 0, r.Int(1) ?? 0), ("$phone", Services.Imaging.PhonePhoto.ScanSetting));
}
