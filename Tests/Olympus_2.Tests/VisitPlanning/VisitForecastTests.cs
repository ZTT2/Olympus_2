using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Services.Planning;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Planning;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>The weather on the visits of the next three days (Q67) and the Practice tab's planning settings (Q14, Q67). No network.</summary>
public class VisitForecastTests
{
    internal static string Answer(DateTime first, int code = 73, double snow = 8, double gust = 40) => $$"""
        {"daily":{"time":["{{first:yyyy-MM-dd}}","{{first.AddDays(1):yyyy-MM-dd}}","{{first.AddDays(2):yyyy-MM-dd}}"],
         "weather_code":[1,{{code}},null],"temperature_2m_max":[4.2,-1,3],"temperature_2m_min":[-3,-8.4,1],
         "rain_sum":[0,0,0],"snowfall_sum":[0,{{snow}},0],"wind_gusts_10m_max":[20,{{gust}},10]} }
        """;

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Theory]
    [InlineData(0, 5, 0, 0, 20, null)]
    [InlineData(61, 5, 12, 0, 40, null)]
    [InlineData(73, -1, 0, 6, 30, "Snow")]
    [InlineData(66, -1, 3, 0, 30, "Ice")]
    [InlineData(61, -2, 3, 0, 30, "Ice")]
    [InlineData(95, 12, 9, 0, 30, "Storm")]
    [InlineData(3, 12, 0, 0, 90, "Storm")]
    public void Snow_ice_and_storms_are_a_warning(int code, double min, double rain, double snow, double gust, string? hazard) =>
        Assert.Equal(hazard, new DayForecast(DateTime.Today, code, min + 5, min, rain, snow, gust).Hazard);

    [Fact]
    public void The_text_follows_the_region_s_units()
    {
        var day = new DayForecast(DateTime.Today, 73, 0, -8, 0, 10.16, 80.4672);
        Assert.Equal("Snow, 10 cm snow · -8 to 0 °C · gusts 80 km/h", day.Text(metric: true));
        Assert.Equal("Snow, 4 in snow · 18 to 32 °F · gusts 50 mph", day.Text(metric: false));
        Assert.Equal("Clear · 0 to 5 °C", new DayForecast(DateTime.Today, 0, 5, -0.3, 0, 0, 10).Text(metric: true));
    }

    [Fact]
    public async Task Only_the_rounded_place_is_sent_and_the_answer_is_kept()
    {
        var today = new DateTime(2026, 12, 15);
        var answer = (string?)Answer(today);
        var web = new FakeWeb(_ => answer);
        var clock = new Clock(new DateTimeOffset(today, TimeSpan.Zero));
        var service = new ForecastService(web, clock);
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal("Snow", (await service.ForDayAsync(39.73921, -104.99025, today.AddDays(1), ct))!.Hazard);
        Assert.Null(await service.ForDayAsync(39.74, -104.99, today.AddDays(2), ct));   // a day without numbers
        var url = Assert.Single(web.Asked).ToString();
        Assert.Contains("latitude=39.7&longitude=-105.0&", url);
        Assert.DoesNotContain("39.73", url);

        clock.Now += ForecastService.Keep;
        answer = null;   // offline: quiet, and not asked again at once
        Assert.Null(await service.ForDayAsync(39.7, -105, today, ct));
        Assert.Null(await service.ForDayAsync(39.7, -105, today, ct));
        Assert.Equal(2, web.Asked.Count);
        Assert.Empty(ForecastService.Parse("<html>"));
        Assert.Empty(ForecastService.Parse("[]"));
    }

    [AvaloniaFact]
    public async Task The_card_is_off_by_default_and_a_warning_offers_reschedule_day()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = Admin;
        var (site, _) = db.AddSiteAndUnit();
        Db.Execute("UPDATE Sites SET Latitude = 39.73921, Longitude = -104.99025 WHERE ID = $id", ("$id", site.SiteID));
        Task(Admin, DateTime.Today.AddDays(1).AddHours(9), DateTime.Today.AddDays(1).AddHours(12), siteId: site.SiteID);
        Task(Admin, DateTime.Today.AddDays(6).AddHours(9), DateTime.Today.AddDays(6).AddHours(12), siteId: site.SiteID);   // too far ahead
        var web = new FakeWeb(_ => Answer(DateTime.Today));
        var before = ForecastService.ForApp;
        ForecastService.ForApp = new ForecastService(web);
        try
        {
            var page = new DashboardViewModel();
            await page.ForecastLoad;
            Assert.False(page.HasForecasts);
            Assert.Empty(web.Asked);

            VisitForecastSetting.Save(true);
            page = new DashboardViewModel();
            await page.ForecastLoad;
            var row = Assert.Single(page.Forecasts);
            Assert.True(row is { PillText: "Snow", Tone: "Warn", OffersReschedule: true });
            Assert.Single(web.Asked);
        }
        finally
        {
            ForecastService.ForApp = before;
        }

        GlobalConfig.currentUser = Account("dreyes", "Dana", "Reyes");
        Assert.ThrowsAny<Exception>(() => VisitForecastSetting.Save(false));
    }

    [AvaloniaFact]
    public void An_administrator_edits_the_holidays_by_hand_and_the_switch_needs_a_region()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        GlobalConfig.currentUser = Admin;
        var page = new PlanningSettingsViewModel((_, _, _) => { });
        page.Load();
        Assert.True(page is { LoadsHolidays: false, ShowsForecast: false, HasNoHolidays: true });

        page.LoadsHolidays = true;
        Assert.False(page.LoadsHolidays);
        Assert.Equal(PublicHolidays.RegionProblem, page.HolidayError);
        page.Region = "us-co";
        Assert.Equal("US-CO", page.Region);
        page.LoadsHolidays = true;
        Assert.True(page.LoadsHolidays && PublicHolidays.LoadsFromInternet);
        Assert.Null(page.HolidayError);

        page.SaveHolidayCommand.Execute(null);
        Assert.NotNull(page.HolidayError);
        (page.Day, page.Name) = (new DateTime(page.Year + 1, 1, 2), "Office closed");
        page.SaveHolidayCommand.Execute(null);
        var typed = Assert.Single(page.List);   // the list went to the day's year
        page.EditCommand.Execute(typed);
        page.Name = "Inventory day";
        page.SaveHolidayCommand.Execute(null);
        Assert.Equal("Inventory day", Assert.Single(page.List).Name);
        Assert.False(page.IsEditing);
        page.RemoveCommand.Execute(page.List[0]);
        Assert.True(page.HasNoHolidays);

        page.ShowsForecast = true;
        Assert.True(VisitForecastSetting.IsOn);
    }
}
