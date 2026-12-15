using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Qc;

namespace Olympus_2.Models.Planning;

/// <summary>
/// The days nobody should plan on without a thought: public holidays and who is away (time off, and Away tasks), for a range of days
/// (Q14). Boards, the timeline, the 12-week horizon and the visit planner shade with it, and <see cref="BookingWarnings"/> warns with it.
/// </summary>
public sealed record PlanningDays(IReadOnlyDictionary<DateTime, string> Holidays, IReadOnlyList<TimeOffEntry> TimeOff)
{
    public static PlanningDays Empty { get; } = new(new Dictionary<DateTime, string>(), Array.Empty<TimeOffEntry>());

    /// <summary>The holiday's name, or null.</summary>
    public string? HolidayOn(DateTime day) => Holidays.GetValueOrDefault(day.Date);

    public IReadOnlyList<string> AwayOn(DateTime day) => TimeOff.Where(t => t.Covers(day)).Select(t => t.Person).Distinct().ToList();

    /// <summary>The time off as load items, for the team's capacity and a person's planned hours.</summary>
    public IEnumerable<LoadItem> AsAway() => TimeOff.Select(t => new LoadItem(t.UserId, t.Person, t.From.Date, t.To.Date.AddDays(1), 0, IsAway: true));

    /// <summary>The holidays and time off of some days, one to a line: "Fri 25 Dec: Christmas Day", "Dana Reyes is away Mon 21 Dec – Wed 23 Dec".</summary>
    public string TextBetween(DateTime from, DateTime to) => string.Join("\n", Holidays.Where(h => h.Key >= from.Date && h.Key <= to.Date).OrderBy(h => h.Key)
        .Select(h => $"{PlanningText.Day(h.Key)}: {h.Value}")
        .Concat(TimeOff.Where(t => t.From.Date <= to.Date && t.To.Date >= from.Date).Select(t => $"{t.Person} is away {t.DaysText}").Distinct()));

    public bool IsAway(int userId, DateTime day) => TimeOff.Any(t => t.UserId == userId && t.Covers(day));

    /// <summary>"Christmas Day" and "Away: Dana Reyes, Lee Cho" on one line; null for an ordinary day. The text of a shaded day.</summary>
    public string? TextFor(DateTime day)
    {
        var away = AwayOn(day);
        var parts = new[] { HolidayOn(day) is { } h ? $"Public holiday: {h}" : null, away.Count == 0 ? null : $"Away: {string.Join(", ", away)}" };
        return string.Join("\n", parts.Where(p => p is not null)) is { Length: > 0 } text ? text : null;
    }

    /// <summary>Reads the range. Away tasks count as time off; a note is never read here.</summary>
    public static PlanningDays Read(DateTime from, DateTime to)
    {
        try
        {
            var off = TimeOffStore.Between(from, to, null);
            off.AddRange(Db.Query("""
                                  SELECT t.AssignedUserID, u.FirstName, u.LastName, u.Username, t.StartAt, t.EndAt
                                  FROM CalendarTasks t JOIN Users u ON u.ID = t.AssignedUserID
                                  WHERE t.Kind = $kind AND t.IsScheduled = 1 AND t.EndAt > $from AND t.StartAt < $to
                                  """,
                r => new TimeOffEntry(0, r.Int(0) ?? 0, PlanningText.Name(r.Str(1), r.Str(2), r.Str(3)), (r.Date(4) ?? DateTime.MinValue).Date,
                    LastDay(r.Date(4) ?? DateTime.MinValue, r.Date(5) ?? DateTime.MinValue)),
                ("$kind", TaskKinds.Store(TaskKind.Away)), ("$from", from.Date), ("$to", to.Date.AddDays(1))));
            return new PlanningDays(PublicHolidays.Between(from, to), off);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return Empty;
        }
    }

    internal static DateTime LastDay(DateTime start, DateTime end) =>
        end > start && end.TimeOfDay == TimeSpan.Zero ? end.Date.AddDays(-1) : end.Date;
}

/// <summary>A booking to check before it is saved: who, where, which units and when. <see cref="IsSiteWork"/>: the person goes to the site.</summary>
public sealed record Booking(int? UserId, string? UserName, int? SiteId, IReadOnlyList<int> UnitIds, DateTime Start, DateTime End, bool IsAllDay, bool IsSiteWork)
{
    public DateTime LastDay => PlanningDays.LastDay(Start, End);

    /// <summary>The booking of a scheduled task; a plain task is not site work, so the site's hours are not asked of it.</summary>
    public static Booking Of(CalendarTask task, DateTime start, DateTime end) =>
        new(task.AssignedUserId > 0 ? task.AssignedUserId : null, task.AssignedUserName, task.WorkSiteId,
            task.VisitUnitIds is { Count: > 0 } units ? units : task.UnitId is { } unit ? new[] { unit } : Array.Empty<int>(),
            start, end, IsWholeDays(start, end), IsSiteWorkTask(task.Kind, task.Name));

    public static bool IsWholeDays(DateTime start, DateTime end) => start.TimeOfDay == TimeSpan.Zero && end.TimeOfDay == TimeSpan.Zero;

    public static bool IsSiteWorkKind(TaskKind kind) => kind is TaskKind.Visit or TaskKind.Retest or TaskKind.TestDue;

    /// <summary>Site work by its kind, or a plain task that Plan Week or Schedule made for a visit or a test that is due (known by its name).</summary>
    public static bool IsSiteWorkTask(TaskKind kind, string? name) => IsSiteWorkKind(kind) || kind == TaskKind.Task && name is not null
        && (name.StartsWith(Testing.WeekPlanner.SiteTaskPrefix, StringComparison.Ordinal) || name.StartsWith(Testing.DueItem.TaskNamePrefix, StringComparison.Ordinal));

    /// <summary>An all-day visit to a site by a person.</summary>
    public static Booking Visit(User person, int? siteId, IReadOnlyList<int> unitIds, DateTime day) =>
        new(person.UserId, person.DisplayName, siteId, unitIds, day.Date, day.Date.AddDays(1), true, true);
}

public enum BookingWarningKind
{
    Holiday,
    Away,
    SiteClosed,
    SiteHours,
    UnitClosed,

    /// <summary>The check itself failed.</summary>
    NotChecked
}

public sealed record BookingWarning(BookingWarningKind Kind, DateTime Day, string Text);

/// <summary>A site's stored hours for the check: its name, its hours (Best contact hours) and its room windows (Room availability).</summary>
public sealed record BookingSite(int Id, string Name, string? Hours, IReadOnlyList<(string Room, string Window)> Rooms);

/// <summary>A unit for the check: its label, room and closed days.</summary>
public sealed record BookingUnit(int Id, string Label, string? Room, IReadOnlyList<QcClosedRange> Closed);

/// <summary>
/// What to say before a visit or task is booked (Q14, Q35): a public holiday, the person's time off, a day the site is closed, a time
/// outside its hours, a unit's closed days. One check for every place that books: the task editor, a card dropped on a day, the
/// tray, the timeline, Plan Week, Plan Visit Days and Reschedule Day. It only ever warns; the person decides. Hours come from the
/// site access card: a unit's own room window when the card has one, else the site's hours. Text the app can't read gives no warning.
/// </summary>
public static class BookingWarnings
{
    /// <summary>The most warnings of one kind shown for one booking.</summary>
    public const int MaxPerKind = 3;

    public static IReadOnlyList<BookingWarning> Check(Booking booking, PlanningDays days, BookingSite? site, IReadOnlyList<BookingUnit> units)
    {
        var found = new List<BookingWarning>();
        for (var day = booking.Start.Date; day <= booking.LastDay && (day - booking.Start.Date).Days < 62; day = day.AddDays(1))
        {
            if (days.HolidayOn(day) is { } holiday) found.Add(new(BookingWarningKind.Holiday, day, $"{PlanningText.Day(day)} is a public holiday ({holiday})."));
            if (booking.UserId is { } user && days.IsAway(user, day))
                found.Add(new(BookingWarningKind.Away, day, $"{(string.IsNullOrWhiteSpace(booking.UserName) ? "The person" : booking.UserName)} is away on {PlanningText.Day(day)}."));
            if (booking.IsSiteWork)
                foreach (var unit in units)
                    if (unit.Closed.FirstOrDefault(c => c.Covers(day)) is { } closed)
                        found.Add(new(BookingWarningKind.UnitClosed, day, $"{unit.Label} is closed on {PlanningText.Day(day)} ({closed.Kind.ToLower(CultureInfo.CurrentCulture)})."));
        }

        if (booking.IsSiteWork && site is not null) found.AddRange(Hours(booking, site, units));
        return found.GroupBy(w => w.Kind).SelectMany(g => g.DistinctBy(w => w.Text).Take(MaxPerKind)).ToList();
    }

    private static IEnumerable<BookingWarning> Hours(Booking booking, BookingSite site, IReadOnlyList<BookingUnit> units)
    {
        // A unit in a room with its own window is judged by it ("CT 2: after 17:00"); the site's hours are for the rest.
        var bySite = units.Count == 0;
        foreach (var unit in units)
        {
            if (SiteAccess.WindowFor(site.Rooms, unit.Room) is not { Length: > 0 } window || SiteHours.Parse(window) is not { } room) bySite = true;
            else if (Warning(room, booking, string.IsNullOrWhiteSpace(unit.Room) ? $"{unit.Label}'s room" : unit.Room!.Trim()) is { } warning) yield return warning;
        }

        if (bySite && SiteHours.Parse(site.Hours) is { } hours && Warning(hours, booking, site.Name) is { } outside) yield return outside;
    }

    private static BookingWarning? Warning(SiteHours hours, Booking booking, string where) =>
        hours.Fit(booking.Start, booking.End, booking.IsAllDay, out var day) switch
        {
            HoursFit.ClosedDay => new(BookingWarningKind.SiteClosed, day, $"{where} is closed on {PlanningText.Day(day)} (hours: {hours.Text})."),
            HoursFit.OutsideHours => new(BookingWarningKind.SiteHours, day,
                $"{booking.Start.ToString("HH:mm", CultureInfo.CurrentCulture)}–{booking.End.ToString("HH:mm", CultureInfo.CurrentCulture)} is outside the hours of {where} ({hours.Text})."),
            _ => null
        };

    /// <summary>Reads what the check needs for one booking and checks it.</summary>
    public static IReadOnlyList<BookingWarning> For(Booking booking) => For(new[] { booking })[0];

    /// <summary>The warnings of each booking, in order, with one read of the days, sites and units they touch.</summary>
    public static IReadOnlyList<IReadOnlyList<BookingWarning>> For(IReadOnlyList<Booking> bookings)
    {
        if (bookings.Count == 0) return Array.Empty<IReadOnlyList<BookingWarning>>();
        var first = bookings.Min(b => b.Start.Date);
        var days = PlanningDays.Read(first, bookings.Max(b => b.LastDay));
        var sites = bookings.Where(b => b.IsSiteWork).Select(b => b.SiteId).OfType<int>().Distinct().Select(ReadSite).OfType<BookingSite>().ToDictionary(s => s.Id);
        var units = ReadUnits(bookings.Where(b => b.IsSiteWork).SelectMany(b => b.UnitIds).Distinct().ToList(), first);
        return bookings.Select(b => Check(b, days, b.SiteId is { } s ? sites.GetValueOrDefault(s) : null,
            b.UnitIds.Select(u => units.GetValueOrDefault(u)).OfType<BookingUnit>().ToList())).ToList();
    }

    public static BookingSite? ReadSite(int siteId)
    {
        var name = Db.Query("SELECT SiteName FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", siteId)).FirstOrDefault();
        if (name is null) return null;
        var access = SiteAccess.For(siteId);
        return new BookingSite(siteId, name, access.ContactHours, access.RoomWindows());
    }

    public static Dictionary<int, BookingUnit> ReadUnits(IReadOnlyCollection<int> unitIds, DateTime from)
    {
        if (unitIds.Count == 0) return new Dictionary<int, BookingUnit>();
        var closed = QcUnitStatus.ClosedFor(unitIds, from);
        var ids = string.Join(",", unitIds.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"SELECT ID, Make, Model, Room FROM Units WHERE ID IN ({ids})",
                r => new BookingUnit(r.Int(0) ?? 0, $"{r.Str(1)} {r.Str(2)}".Trim(), r.Str(3), closed[r.Int(0) ?? 0].ToList()))
            .ToDictionary(u => u.Id);
    }

    /// <summary>One warning to a line.</summary>
    public static string Text(IEnumerable<BookingWarning> warnings) => string.Join("\n", warnings.Select(w => w.Text));
}
