using System.Net;
using System.Net.Http;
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
    /// <summary>The three answers of api.weather.gov, by address: a place, its forecast (day and night periods from the night before <paramref name="first"/>) and its alerts.</summary>
    internal static Func<Uri, string?> Weather(DateTime first, string sky = "Snow Likely", string detail = "", string? alert = null) => address =>
    {
        if (address.AbsolutePath.StartsWith("/points/", StringComparison.Ordinal)) return Point("https://api.weather.gov/gridpoints/BOU/62,61/forecast");
        if (address.AbsolutePath.StartsWith("/alerts/", StringComparison.Ordinal))
            return alert is null ? """{"type":"FeatureCollection","features":[]}""" : Alerts((alert, "Actual", "Alert", first.AddDays(1).AddHours(6), first.AddDays(2)));
        var periods = Enumerable.Range(0, 8).Select(i =>
        {
            var start = first.AddHours(-6 + 12 * i);
            var night = i % 2 == 0;
            return Period(start, night ? 18 : 30, i == 3 ? sky : night ? "Mostly Clear" : "Sunny", i == 3 ? detail : "");   // i 3: tomorrow's day
        });
        return $$"""{"properties":{"units":"us","periods":[{{string.Join(",", periods)}}]} }""";
    };

    private static string Point(string forecast) => $$"""{"properties":{"gridId":"BOU","forecast":"{{forecast}}"} }""";

    private static string Period(DateTime start, int temperature, string sky, string detail) =>
        $$"""{"startTime":"{{start:yyyy-MM-ddTHH:mm:ss}}-07:00","endTime":"{{start.AddHours(12):yyyy-MM-ddTHH:mm:ss}}-07:00","temperature":{{temperature}},"temperatureUnit":"F","shortForecast":"{{sky}}","detailedForecast":"{{detail}}"}""";

    private static string Alerts(params (string Event, string Status, string Type, DateTime From, DateTime Until)[] alerts) =>
        $$"""{"features":[{{string.Join(",", alerts.Select(a => $$"""{"properties":{"event":"{{a.Event}}","status":"{{a.Status}}","messageType":"{{a.Type}}","onset":"{{a.From:yyyy-MM-ddTHH:mm:ss}}-07:00","ends":"{{a.Until:yyyy-MM-ddTHH:mm:ss}}-07:00"} }"""))}}]}""";

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Full answers (status, headers) instead of the network; it keeps what was sent.</summary>
    private sealed class FakeServer(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return System.Threading.Tasks.Task.FromResult(answer(request.RequestUri!));
        }
    }

    private static readonly DateTime Today = new(2026, 12, 15);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpResponseMessage Ok(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };

    private static HttpResponseMessage SentTo(string address)
    {
        var answer = new HttpResponseMessage(HttpStatusCode.MovedPermanently);
        answer.Headers.Location = new Uri(address, UriKind.RelativeOrAbsolute);
        return answer;
    }

    [Theory]
    [InlineData("Sunny", "", null)]
    [InlineData("Slight Chance Light Snow then Mostly Cloudy", "", null)]
    [InlineData("Chance Showers And Thunderstorms", "", null)]
    [InlineData("Scattered Showers And Thunderstorms", "", null)]
    [InlineData("Showers And Thunderstorms Likely", "", "Storm")]
    [InlineData("Cloudy then Chance Light Snow", "", "Snow")]
    [InlineData("Blizzard", "", "Snow")]
    [InlineData("Snow And Freezing Rain Likely", "", "Ice")]
    [InlineData("Wintry Mix", "", "Ice")]
    [InlineData("Windy", "West wind 30 to 35 mph, with gusts as high as 55 mph.", "Storm")]
    [InlineData("Breezy", "West wind 15 mph, with gusts as high as 25 mph.", null)]
    public void The_forecast_text_warns_of_snow_ice_and_storms(string sky, string detail, string? hazard)
    {
        var start = new DateTimeOffset(Today, TimeSpan.FromHours(-7));
        Assert.Equal(hazard, new ForecastPeriod(start, start.AddHours(12), sky, 30, ForecastPeriod.GustIn(detail)).Hazard);
    }

    [Theory]
    [InlineData("Winter Storm Warning", "Winter weather")]
    [InlineData("Ice Storm Warning", "Ice")]
    [InlineData("Blizzard Warning", "Snow")]
    [InlineData("High Wind Warning", "Storm")]
    [InlineData("Severe Thunderstorm Watch", "Storm")]
    [InlineData("Heat Advisory", null)]
    [InlineData("Rip Current Statement", null)]
    public async Task An_alert_of_the_day_is_the_warning(string name, string? hazard)
    {
        var service = new ForecastService(new FakeWeb(Weather(Today, "Sunny", alert: name)));
        var tomorrow = (await service.ForDayAsync(39.74, -104.99, Today.AddDays(1), Ct))!;
        Assert.Equal(hazard, tomorrow.Hazard);
        Assert.Equal(hazard ?? "No warning", tomorrow.PillText);
        Assert.Equal(hazard is not null, tomorrow.Text(metric: false).StartsWith(name, StringComparison.Ordinal));
        Assert.Null((await service.ForDayAsync(39.74, -104.99, Today, Ct))!.Hazard);   // the alert starts tomorrow
    }

    [Fact]
    public void Tests_and_cancelled_alerts_are_left_out_and_a_broken_answer_is_not_an_empty_one()
    {
        Assert.Equal("Blizzard Warning", Assert.Single(WeatherGov.Alerts(Alerts(("Winter Storm Warning", "Test", "Alert", Today, Today),
            ("High Wind Warning", "Actual", "Cancel", Today, Today), ("Blizzard Warning", "Actual", "Update", Today, Today)))!).Event);
        Assert.Empty(WeatherGov.Alerts("""{"features":[]}""")!);
        foreach (var broken in new[] { "", "<html>", "[]", "{}", """{"features":3}""", """{"properties":[]}""" })
        {
            Assert.Null(WeatherGov.Alerts(broken));
            Assert.Null(WeatherGov.Periods(broken));
            Assert.Null(WeatherGov.ForecastAddress(broken));
        }
    }

    [Fact]
    public void The_text_follows_the_region_s_units()
    {
        var day = new DayForecast(Today, "Snow Likely", 18, 32, 50, "Winter weather", ["Winter Storm Warning"], true);
        Assert.Equal("Winter Storm Warning · Snow Likely · 18 to 32 °F · gusts 50 mph", day.Text(metric: false));
        Assert.Equal("Winter Storm Warning · Snow Likely · -8 to 0 °C · gusts 80 km/h", day.Text(metric: true));
        Assert.Equal("Sunny · 41 °F", new DayForecast(Today, "Sunny", 41, 41, 10, null, [], true).Text(metric: false));
    }

    [Fact]
    public void Snow_in_the_night_before_is_a_warning_that_names_the_night()
    {
        var night = new ForecastPeriod(new DateTimeOffset(Today.AddHours(-6), TimeSpan.FromHours(-7)), new DateTimeOffset(Today.AddHours(6), TimeSpan.FromHours(-7)), "Snow", 18, 0);
        var day = new ForecastPeriod(night.End, night.End.AddHours(12), "Sunny", 30, 0);
        var forecast = DayForecast.For(Today, [night, day], [])!;
        Assert.Equal("Snow", forecast.Hazard);
        Assert.Equal("Snow the night before, then Sunny · 18 to 30 °F", forecast.Text(metric: false));
        Assert.Null(DayForecast.For(Today.AddDays(5), [night, day], []));
    }

    [Fact]
    public async Task Only_the_rounded_place_is_sent_and_the_answers_are_kept()
    {
        var offline = false;
        var weather = Weather(Today);
        var web = new FakeServer(u => offline ? throw new HttpRequestException("offline") : Ok(weather(u)!));
        var clock = new Clock(new DateTimeOffset(Today, TimeSpan.Zero));
        var service = new ForecastService(web, clock);
        Assert.Equal("Snow", (await service.ForDayAsync(39.73921, -104.99825, Today.AddDays(1), Ct))!.Hazard);
        Assert.Null((await service.ForDayAsync(39.74, -105, Today, Ct))!.Hazard);   // the same rounded place: not asked again
        Assert.Equal(new[] { "https://api.weather.gov/points/39.74,-105", "https://api.weather.gov/gridpoints/BOU/62,61/forecast", "https://api.weather.gov/alerts/active?point=39.74,-105" },
            web.Asked.Select(r => r.RequestUri!.ToString()));
        Assert.All(web.Asked, r => Assert.Equal("Olympus desktop app", r.Headers.UserAgent.ToString()));

        clock.Now += ForecastService.KeepAlerts;
        await service.ForDayAsync(39.74, -105, Today, Ct);
        Assert.StartsWith("/alerts/", web.Asked[^1].RequestUri!.AbsolutePath);
        Assert.Equal(4, web.Asked.Count);

        clock.Now += ForecastService.KeepForecast;
        await service.ForDayAsync(39.74, -105, Today, Ct);
        Assert.Equal(6, web.Asked.Count);   // forecast and alerts; the grid point is still known

        offline = true;   // quiet, and not asked again at once
        clock.Now += ForecastService.KeepForecast;
        Assert.Null(await service.ForDayAsync(39.74, -105, Today, Ct));
        var asked = web.Asked.Count;
        Assert.Null(await service.ForDayAsync(39.74, -105, Today, Ct));
        Assert.Equal(asked, web.Asked.Count);
    }

    [Fact]
    public async Task Alerts_that_can_t_be_read_are_never_no_warning()
    {
        var weather = Weather(Today, "Sunny");
        var service = new ForecastService(new FakeWeb(u => u.AbsolutePath.StartsWith("/alerts/", StringComparison.Ordinal) ? "<html>" : weather(u)));
        var day = (await service.ForDayAsync(39.74, -105, Today.AddDays(1), Ct))!;
        Assert.Null(day.Hazard);
        Assert.Equal("Alerts not read", day.PillText);
    }

    [Fact]
    public async Task A_site_outside_the_united_states_has_no_forecast_and_is_not_asked_again()
    {
        var web = new FakeServer(_ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") });
        var clock = new Clock(new DateTimeOffset(Today, TimeSpan.Zero));
        var service = new ForecastService(web, clock);
        Assert.Null(await service.ForDayAsync(48.86, 2.35, Today, Ct));
        clock.Now += ForecastService.KeepForecast;
        Assert.Null(await service.ForDayAsync(48.86, 2.35, Today, Ct));
        Assert.Single(web.Asked);
    }

    [Theory]
    [InlineData("http://api.weather.gov/gridpoints/BOU/62,61/forecast")]
    [InlineData("https://example.com/gridpoints/BOU/62,61/forecast")]
    [InlineData("https://api.weather.gov.example.com/forecast")]
    [InlineData("https://api.weather.gov@example.com/forecast")]
    [InlineData("https://user@api.weather.gov/forecast")]
    [InlineData("https://api.weather.gov:8443/forecast")]
    [InlineData("file:///c:/forecast.json")]
    [InlineData("/gridpoints/BOU/62,61/forecast")]
    public async Task An_address_on_another_host_is_never_asked(string address)
    {
        var weather = Weather(Today);
        var named = new FakeServer(u => Ok(u.AbsolutePath.StartsWith("/points/", StringComparison.Ordinal) ? Point(address) : weather(u)!));
        Assert.Null(await new ForecastService(named).ForDayAsync(39.74, -105, Today, Ct));
        Assert.All(named.Asked, r => Assert.StartsWith("https://api.weather.gov/", r.RequestUri!.ToString()));
        Assert.DoesNotContain(named.Asked, r => r.RequestUri!.AbsolutePath.Contains("forecast", StringComparison.Ordinal));

        if (address.StartsWith('/')) return;   // a redirect within the host is followed, see below
        var sent = new FakeServer(_ => SentTo(address));
        Assert.Null(await new ForecastService(sent).ForDayAsync(39.74, -105, Today, Ct));
        Assert.All(sent.Asked, r => Assert.StartsWith("https://api.weather.gov/", r.RequestUri!.ToString()));
        Assert.Equal(2, sent.Asked.Count);   // the place and the alerts, each once
    }

    [Fact]
    public async Task A_redirect_on_the_service_s_own_host_is_followed_but_not_for_ever()
    {
        var weather = Weather(Today);
        var web = new FakeServer(u => u.AbsolutePath == "/points/39.74,-105" ? SentTo("/points/39.740,-105") : Ok(weather(u)!));
        Assert.NotNull(await new ForecastService(web).ForDayAsync(39.74, -105, Today, Ct));
        var loop = new FakeServer(u => SentTo(u.ToString()));
        Assert.Null(await new ForecastService(loop).ForDayAsync(39.74, -105, Today, Ct));
        Assert.Equal(6, loop.Asked.Count);   // three for the place, three for the alerts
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
        var web = new FakeWeb(Weather(DateTime.Today));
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
            Assert.Equal(3, web.Asked.Count);   // the place, its forecast, its alerts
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
