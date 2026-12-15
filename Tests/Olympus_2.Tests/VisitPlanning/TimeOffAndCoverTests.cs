using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Planning;
using Olympus_2.Services.Planning;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>Time off, public holidays and cover for a colleague in the database (Q14, Q16).</summary>
public class TimeOffAndCoverTests
{
    private static readonly DateTime Monday = new(2026, 12, 21);

    [Fact]
    public void The_note_is_read_by_its_person_and_administrators_and_never_enters_the_audit_trail()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        GlobalConfig.currentUser = dana;
        var id = TimeOffStore.Save(0, dana.UserId!.Value, Monday, Monday.AddDays(3), "Knee operation", dana);
        TimeOffStore.Save(id, dana.UserId.Value, Monday, Monday.AddDays(4), "Knee operation, home by Friday", dana);

        Assert.Equal("Knee operation, home by Friday", Assert.Single(TimeOffStore.Between(Monday, Monday, dana)).Note);
        Assert.NotNull(Assert.Single(TimeOffStore.Between(Monday, Monday, admin)).Note);
        var seen = Assert.Single(TimeOffStore.Between(Monday.AddDays(4), Monday.AddDays(9), lee));
        Assert.Equal(("Dana Reyes", null), (seen.Person, seen.Note));
        Assert.Empty(TimeOffStore.Between(Monday.AddDays(5), Monday.AddDays(9), lee));
        Assert.DoesNotContain(AuditTrail.Recent(), e => $"{e.OldValue}{e.NewValue}".Contains("Knee", StringComparison.Ordinal));

        Assert.Throws<UnauthorizedAccessException>(() => TimeOffStore.Save(0, dana.UserId.Value, Monday, Monday, null, lee));
        Assert.Throws<UnauthorizedAccessException>(() => TimeOffStore.Delete(id, lee));
        Assert.Throws<ArgumentException>(() => TimeOffStore.Save(0, dana.UserId.Value, Monday, Monday.AddDays(-1), null, dana));
        TimeOffStore.Save(0, lee.UserId!.Value, Monday, Monday, null, admin);   // an administrator marks a colleague's
        TimeOffStore.Delete(id, dana);
        Assert.Equal("Lee Cho", Assert.Single(TimeOffStore.Between(Monday, Monday, admin)).Person);
        Assert.Equal(0, Db.CountRows("TimeOffNotes"));
    }

    [Fact]
    public void Deleting_an_account_takes_its_time_off_and_cover_along()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        GlobalConfig.currentUser = admin;
        TimeOffStore.Save(0, dana.UserId!.Value, Monday, Monday, "x", admin);
        WorkCoverStore.Add(dana.UserId.Value, lee.UserId!.Value, Monday, Monday, admin);
        WorkCoverStore.Add(lee.UserId.Value, dana.UserId.Value, Monday, Monday, admin);
        UserManager.DeleteUser(dana.UserId, admin.UserId);
        Assert.Equal((0, 0, 0), (Db.CountRows("TimeOff"), Db.CountRows("TimeOffNotes"), Db.CountRows("WorkCover")));
    }

    [Fact]
    public void Cover_is_resolved_on_the_day_and_ends_by_itself()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, lee) = (Admin, Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        var trainee = Account("tina", "Tina", "Trainee", AccessLevels.Trainee);
        GlobalConfig.currentUser = dana;
        Assert.Throws<UnauthorizedAccessException>(() => WorkCoverStore.Add(dana.UserId!.Value, lee.UserId!.Value, Monday, Monday.AddDays(4), lee));
        Assert.Throws<ArgumentException>(() => WorkCoverStore.Add(dana.UserId!.Value, dana.UserId.Value, Monday, Monday, dana));
        Assert.Throws<InvalidOperationException>(() => WorkCoverStore.Add(dana.UserId!.Value, trainee.UserId!.Value, Monday, Monday, dana));
        var id = WorkCoverStore.Add(dana.UserId!.Value, lee.UserId!.Value, Monday, Monday.AddDays(4), dana);
        Assert.Throws<InvalidOperationException>(() => WorkCoverStore.Add(dana.UserId.Value, lee.UserId.Value, Monday.AddDays(4), Monday.AddDays(6), dana));

        Assert.True(WorkCoverStore.For(lee, Monday.AddDays(-1)).IsEmpty);
        var cover = WorkCoverStore.For(lee, Monday.AddDays(4));
        Assert.True(cover.Covers("dana reyes "));
        Assert.Equal("Cover for Dana Reyes", cover.MarkFor("Dana Reyes"));
        Assert.Null(cover.MarkFor("Lee Cho"));
        Assert.Equal("You cover for Dana Reyes until Fri 25 Dec", cover.Summary);
        Assert.True(WorkCoverStore.For(lee, Monday.AddDays(5)).IsEmpty);   // back by itself
        Assert.True(WorkCoverStore.For(dana, Monday).IsEmpty);
        Assert.Throws<UnauthorizedAccessException>(() => WorkCoverStore.Delete(id, lee));
        WorkCoverStore.Delete(id, dana);
        Assert.True(WorkCoverStore.For(lee, Monday).IsEmpty);
    }

    private const string Answer = """
                                  [{"date":"2026-07-04","localName":"Independence Day","name":"Independence Day","countryCode":"US","global":true,"counties":null,"types":["Public"]},
                                   {"date":"2026-04-03","localName":"Good Friday","name":"Good Friday","global":false,"counties":["US-CT","US-DE"],"types":["Public"]},
                                   {"date":"2026-10-12","localName":"Columbus Day","name":"Columbus Day","global":false,"counties":["US-CO"],"types":["Public","Bank"]},
                                   {"date":"2026-02-14","localName":"Valentine","name":"Valentine's Day","global":true,"counties":null,"types":["Observance"]},
                                   {"date":"nonsense","name":"Broken"}]
                                  """;

    [Fact]
    public async Task Holidays_load_for_the_region_once_and_a_removed_one_stays_out()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        GlobalConfig.currentUser = Admin;
        var web = new FakeWeb(u => u.AbsolutePath.Contains("2026", StringComparison.Ordinal) ? Answer : "[]");
        var service = new HolidayService(web);
        Assert.Equal(0, await service.LoadAsync(Monday, false, TestContext.Current.CancellationToken));
        Assert.Empty(web.Asked);   // off by default: nothing is asked

        Assert.Throws<ArgumentException>(() => PublicHolidays.SaveSettings(true, ""));
        Assert.Throws<ArgumentException>(() => PublicHolidays.SaveSettings(true, "Colorado"));
        PublicHolidays.SaveSettings(true, " us-co ");
        Assert.Equal(2, await service.LoadAsync(Monday, false, TestContext.Current.CancellationToken));
        Assert.Equal("https://date.nager.at/api/v3/PublicHolidays/2026/US", web.Asked[0].ToString());   // the year and the country, nothing else
        var year = PublicHolidays.Between(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
        Assert.Equal(["Independence Day", "Columbus Day"], year.Values.Order().Reverse());

        var columbus = PublicHolidays.All(new DateTime(2026, 10, 1), new DateTime(2026, 10, 31)).Single();
        PublicHolidays.Remove(columbus.Id);
        var july = PublicHolidays.All(new DateTime(2026, 7, 1), new DateTime(2026, 7, 31)).Single();
        PublicHolidays.Save(july.Id, new DateTime(2026, 7, 3), "Independence Day (observed)");
        Assert.Equal(0, await service.LoadAsync(Monday, false, TestContext.Current.CancellationToken));   // nothing comes back
        Assert.True(PublicHolidays.All(new DateTime(2026, 7, 4), new DateTime(2026, 7, 4)).Single().IsOff);   // the loaded day is kept, switched off
        Assert.Equal("Independence Day (observed)", Assert.Single(PublicHolidays.Between(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31))).Value);
        PublicHolidays.Restore(columbus.Id);
        Assert.Equal(2, PublicHolidays.Between(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31)).Count);

        var typed = PublicHolidays.Save(0, new DateTime(2026, 12, 24), "Office closed");
        Assert.Throws<InvalidOperationException>(() => PublicHolidays.Save(0, new DateTime(2026, 12, 24), "office closed"));
        PublicHolidays.SaveSettings(false, "CA");
        Assert.Equal("Office closed", Assert.Single(PublicHolidays.Between(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31))).Value);   // another region: only the typed day
        PublicHolidays.Remove(typed);
        Assert.Empty(PublicHolidays.All(new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)));

        GlobalConfig.currentUser = Account("dreyes", "Dana", "Reyes");
        Assert.ThrowsAny<Exception>(() => PublicHolidays.Save(0, Monday, "Mine"));
        Assert.ThrowsAny<Exception>(() => PublicHolidays.SaveSettings(true, "US"));
        Assert.ThrowsAny<Exception>(() => PublicHolidays.Store("US", []));
    }

    /// <summary>The answer is limited: one megabyte, the year that was asked for, and 100 days.</summary>
    [Fact]
    public async Task A_holiday_answer_is_kept_within_limits()
    {
        string Day(DateTime d, int n) => $"{{\"date\":\"{d:yyyy-MM-dd}\",\"name\":\"Day {n}\",\"counties\":null,\"types\":[\"Public\"]}}";
        var many = "[" + string.Join(',', Enumerable.Range(0, 300).Select(i => Day(new DateTime(2026, 1, 1).AddDays(i), i))) + "," + Day(new DateTime(2031, 1, 1), 999) + "]";
        var year = await new HolidayService(new FakeWeb(_ => many)).GetAsync(2026, "US", TestContext.Current.CancellationToken);
        Assert.Equal(HolidayService.MaxDays, year.Count);
        Assert.All(year, h => Assert.Equal(2026, h.Day.Year));
        Assert.Empty(await new HolidayService(new FakeWeb(_ => many)).GetAsync(2027, "US", TestContext.Current.CancellationToken));

        var huge = "[" + Day(new DateTime(2026, 1, 1), 1) + new string(' ', HolidayService.MaxBytes) + "]";
        await Assert.ThrowsAsync<HttpRequestException>(() => new HolidayService(new FakeWeb(_ => huge)).GetAsync(2026, "US", TestContext.Current.CancellationToken));
        using var db = TestDatabase.Create(includeSuites: true);
        var admin = Admin;
        GlobalConfig.currentUser = admin;
        PublicHolidays.SaveSettings(true, "US");
        await new HolidayService(new FakeWeb(_ => huge)).LoadMissingQuietlyAsync(admin, Monday);   // quiet
        Assert.Equal(0, Db.CountRows("PublicHolidays"));
    }

    [Fact]
    public async Task The_yearly_load_is_quiet_offline_and_runs_for_administrators_only()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var admin = Admin;
        GlobalConfig.currentUser = admin;
        PublicHolidays.SaveSettings(true, "US");
        var offline = new FakeWeb(_ => null);
        await new HolidayService(offline).LoadMissingQuietlyAsync(admin, Monday);
        Assert.Single(offline.Asked);
        Assert.Equal(0, Db.CountRows("PublicHolidays"));
        var web = new FakeWeb(_ => Answer);
        await new HolidayService(web).LoadMissingQuietlyAsync(Account("dreyes", "Dana", "Reyes"), Monday);
        Assert.Empty(web.Asked);
        await new HolidayService(web).LoadMissingQuietlyAsync(admin, Monday);
        web.Asked.Clear();
        await new HolidayService(web).LoadMissingQuietlyAsync(admin, Monday);
        Assert.DoesNotContain(web.Asked, u => u.ToString().Contains("2026", StringComparison.Ordinal));   // the year is there already
        Assert.Empty(HolidayService.Parse("<html>"));
        Assert.Empty(HolidayService.Parse("{\"status\":404}"));
    }
}
