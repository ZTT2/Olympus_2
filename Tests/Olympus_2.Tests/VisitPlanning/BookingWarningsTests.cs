using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>What is said before a booking (Q14, Q35): holidays, time off, closed days and hours; nothing for text that can't be read.</summary>
public class BookingWarningsTests
{
    private static readonly DateTime Friday = new(2026, 12, 18), Christmas = new(2026, 12, 25);

    private static Booking Visit(DateTime start, DateTime end, params int[] units) => new(7, "Dana Reyes", 3, units, start, end, Booking.IsWholeDays(start, end), true);

    private static readonly BookingSite Site = new(3, "Mercy Hospital", "Mon-Fri 8-17", SiteAccess.ParseRoomWindows("CT 2: after 17:00"));

    [Fact]
    public void A_holiday_and_time_off_are_named()
    {
        var days = new PlanningDays(new Dictionary<DateTime, string> { [Christmas] = "Christmas Day" },
            [new TimeOffEntry(1, 7, "Dana Reyes", Christmas.AddDays(-1), Christmas), new TimeOffEntry(2, 8, "Lee Cho", Christmas, Christmas)]);
        var found = BookingWarnings.Check(Visit(Christmas, Christmas.AddDays(1)), days, null, []);
        Assert.Equal([BookingWarningKind.Holiday, BookingWarningKind.Away], found.Select(w => w.Kind));
        Assert.Equal("Fri 25 Dec is a public holiday (Christmas Day).", found[0].Text);
        Assert.Equal("Dana Reyes is away on Fri 25 Dec.", found[1].Text);
        Assert.Equal("Public holiday: Christmas Day\nAway: Dana Reyes, Lee Cho", days.TextFor(Christmas));
        Assert.Null(days.TextFor(Christmas.AddDays(3)));
        Assert.Empty(BookingWarnings.Check(Visit(Friday, Friday.AddDays(1)), days, null, []));
    }

    [Fact]
    public void Site_hours_room_windows_and_a_units_closed_days_are_checked_for_site_work_only()
    {
        var inRoom = new BookingUnit(1, "GE Revolution", "CT 2", []);
        var elsewhere = new BookingUnit(2, "Siemens Ysio", "X-ray 1", [new QcClosedRange(1, 2, Friday, Friday, QcClosedRange.ServiceCall, null)]);
        var evening = Visit(Friday.AddHours(17), Friday.AddHours(19), 1);
        Assert.Empty(BookingWarnings.Check(evening, PlanningDays.Empty, Site, [inRoom]));   // the room's own window wins over the site's hours
        var morning = BookingWarnings.Check(Visit(Friday.AddHours(9), Friday.AddHours(11), 1), PlanningDays.Empty, Site, [inRoom]);
        Assert.Equal("09:00–11:00 is outside the hours of CT 2 (after 17:00).", Assert.Single(morning).Text);

        var both = BookingWarnings.Check(Visit(Friday.AddHours(17), Friday.AddHours(19), 1, 2), PlanningDays.Empty, Site, [inRoom, elsewhere]);
        Assert.Equal([BookingWarningKind.UnitClosed, BookingWarningKind.SiteHours], both.Select(w => w.Kind));
        Assert.Contains("Siemens Ysio is closed on Fri 18 Dec (service call)", both[0].Text);

        var saturday = BookingWarnings.Check(Visit(Friday.AddDays(1), Friday.AddDays(2)), PlanningDays.Empty, Site, []);
        Assert.Equal("Mercy Hospital is closed on Sat 19 Dec (hours: Mon-Fri 8-17).", Assert.Single(saturday).Text);
        Assert.Empty(BookingWarnings.Check(Visit(Friday.AddDays(1), Friday.AddDays(2)) with { IsSiteWork = false }, PlanningDays.Empty, Site, [elsewhere]));
        Assert.Empty(BookingWarnings.Check(Visit(Friday.AddDays(1), Friday.AddDays(2)), PlanningDays.Empty, Site with { Hours = "call first" }, []));
    }

    [Fact]
    public void The_stored_site_unit_time_off_and_holiday_are_read()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = Admin;
        var dana = Account("dreyes", "Dana", "Reyes");
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit("Mercy Hospital");
        SiteAccess.Save(new SiteAccessInfo(site.SiteID!.Value, ContactHours: "Mon-Fri 8-17"));
        QcUnitStatus.AddClosed(unit.id!.Value, Christmas, Christmas, QcClosedRange.Down, null, null);
        PublicHolidays.Save(0, Christmas, "Christmas Day");
        TimeOffStore.Save(0, dana.UserId!.Value, Christmas, Christmas.AddDays(3), "private", admin);

        var task = new CalendarTask { AssignedUserId = dana.UserId.Value, AssignedUserName = dana.DisplayName, Kind = TaskKind.Visit, SiteId = site.SiteID, VisitUnitIds = [unit.id.Value] };
        var found = BookingWarnings.For(Booking.Of(task, Christmas.AddHours(18), Christmas.AddHours(19)));
        Assert.Equal([BookingWarningKind.Holiday, BookingWarningKind.Away, BookingWarningKind.UnitClosed, BookingWarningKind.SiteHours], found.Select(w => w.Kind));
        Assert.DoesNotContain("private", BookingWarnings.Text(found));
        Assert.DoesNotContain("dreyes", BookingWarnings.Text(found));
        Assert.Empty(BookingWarnings.For(Booking.Of(task, Friday.AddHours(9), Friday.AddHours(10))));
    }

    [Fact]
    public void An_away_task_counts_as_time_off()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var dana = Account("dreyes", "Dana", "Reyes");
        GlobalConfig.currentUser = dana;
        PlanningTestData.Task(dana, Friday, Friday.AddDays(1), "Course", TaskKind.Away);
        Assert.True(PlanningDays.Read(Friday.AddDays(-2), Friday.AddDays(2)).IsAway(dana.UserId!.Value, Friday));
        Assert.False(PlanningDays.Read(Friday.AddDays(1), Friday.AddDays(2)).IsAway(dana.UserId!.Value, Friday.AddDays(1)));
    }
}
