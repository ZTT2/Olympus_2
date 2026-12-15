using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Planning;

namespace Olympus_2.Services.Planning;

/// <summary>
/// The weather at a place for the next days from the US National Weather Service (api.weather.gov: open data, no key, no account, any
/// use; Q67). The only thing sent is the place rounded to two decimals (about 1 km; one decimal would move a site near water into a marine zone, without the land's alerts), with a User-Agent that names the program and
/// nobody. The service answers a place with the address of its forecast; only https addresses on its own host are followed, redirects
/// included. The grid point is kept for a day, the forecast for three hours, the alerts for half an hour and a failure for ten minutes,
/// in memory only. Offline, or for a place outside the United States, the answer is null and nothing is said. Callers check
/// <see cref="VisitForecastSetting.IsOn"/> first.
/// </summary>
public sealed class ForecastService
{
    public const string Host = "api.weather.gov", UserAgent = "Olympus desktop app";
    public const string Attribution = "Source: US National Weather Service (weather.gov)";

    /// <summary>The largest answer that is read (1 MB).</summary>
    public const int MaxBytes = 1024 * 1024;

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6), KeepGrid = TimeSpan.FromDays(1), KeepForecast = TimeSpan.FromHours(3),
        KeepAlerts = TimeSpan.FromMinutes(30), KeepFailure = TimeSpan.FromMinutes(10);

    private const int MaxRedirects = 2;

    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<(double, double), Place> _places = new();

    /// <param name="handler">For tests: answers instead of the network.</param>
    /// <param name="clock">For tests: the time the kept answers run out.</param>
    public ForecastService(HttpMessageHandler? handler = null, TimeProvider? clock = null)
    {
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })   // a redirect is checked here first
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = Timeout;
        _http.MaxResponseContentBufferSize = MaxBytes;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/geo+json"));
        _clock = clock ?? TimeProvider.System;
    }

    private static ForecastService _app = new();

    /// <summary>The app's service; tests and the screenshot harness put their own here.</summary>
    public static ForecastService ForApp
    {
        get => _app;
        internal set => _app = value;
    }

    /// <summary>The place as it is sent: two decimals.</summary>
    public static (double Latitude, double Longitude) Rounded(double latitude, double longitude) => (Math.Round(latitude, 2), Math.Round(longitude, 2));

    // No trailing zeros, the service's own form of a point.
    private static string PointText(double latitude, double longitude)
    {
        var (lat, lon) = Rounded(latitude, longitude);
        return string.Create(CultureInfo.InvariantCulture, $"{lat:0.##},{lon:0.##}");
    }

    public static Uri PointAddress(double latitude, double longitude) => new($"https://{Host}/points/{PointText(latitude, longitude)}");
    public static Uri AlertsAddress(double latitude, double longitude) => new($"https://{Host}/alerts/active?point={PointText(latitude, longitude)}");

    /// <summary>An address from an answer may be asked: https, the service's own host and port, and no name or password in it.</summary>
    public static bool IsAllowed(Uri? address) =>
        address is { IsAbsoluteUri: true } && address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort && address.UserInfo.Length == 0
        && string.Equals(address.Host, Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>The place's weather on <paramref name="day"/>; null when offline, outside the United States or too far ahead.</summary>
    public async Task<DayForecast?> ForDayAsync(double latitude, double longitude, DateTime day, CancellationToken ct = default)
    {
        var place = _places.GetOrAdd(Rounded(latitude, longitude), _ => new Place());
        await place.Gate.WaitAsync(ct).ConfigureAwait(false);   // two visits to a site ask once
        try
        {
            var now = _clock.GetUtcNow();
            if (place.ForecastUntil <= now) await ReadForecast(place, latitude, longitude, now, ct).ConfigureAwait(false);
            if (place.IsOutside) return null;
            if (place.AlertsUntil <= now) await ReadAlerts(place, latitude, longitude, now, ct).ConfigureAwait(false);
            return DayForecast.For(day, place.Periods ?? Array.Empty<ForecastPeriod>(), place.Alerts);
        }
        finally
        {
            place.Gate.Release();
        }
    }

    private async Task ReadForecast(Place place, double latitude, double longitude, DateTimeOffset now, CancellationToken ct)
    {
        if (place.Grid is null || place.GridUntil <= now)
        {
            var (status, text) = await Ask(PointAddress(latitude, longitude), ct).ConfigureAwait(false);
            place.IsOutside = status == HttpStatusCode.NotFound;
            place.Grid = text is not null && WeatherGov.ForecastAddress(text) is { } address && IsAllowed(address) ? address : null;
            place.GridUntil = now + KeepGrid;
        }

        place.Periods = null;
        if (place.Grid is { } grid)
        {
            var (_, text) = await Ask(grid, ct).ConfigureAwait(false);
            if (text is not null && WeatherGov.Periods(text) is { Count: > 0 } periods) place.Periods = periods;
            else place.Grid = null;   // the grid point of a place may change: ask for it again next time
        }

        place.ForecastUntil = now + (place.IsOutside ? KeepGrid : place.Periods is null ? KeepFailure : KeepForecast);
    }

    private async Task ReadAlerts(Place place, double latitude, double longitude, DateTimeOffset now, CancellationToken ct)
    {
        var (_, text) = await Ask(AlertsAddress(latitude, longitude), ct).ConfigureAwait(false);
        place.Alerts = text is null ? null : WeatherGov.Alerts(text);
        place.AlertsUntil = now + (place.Alerts is null ? KeepFailure : KeepAlerts);
    }

    /// <summary>One answer; no text when offline, refused, too slow, too large or sent on to another host.</summary>
    private async Task<(HttpStatusCode? Status, string? Text)> Ask(Uri address, CancellationToken ct)
    {
        try
        {
            for (var redirects = 0; redirects <= MaxRedirects && IsAllowed(address); redirects++)
            {
                using var answer = await _http.GetAsync(address, ct).ConfigureAwait(false);
                if (answer.IsSuccessStatusCode) return (answer.StatusCode, await answer.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                if ((int)answer.StatusCode is < 300 or >= 400 || answer.Headers.Location is not { } next) return (answer.StatusCode, null);
                address = new Uri(address, next);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or UriFormatException)
        {
            ct.ThrowIfCancellationRequested();
            LogService.Info($"The visit forecast was not read: {e.GetType().Name}");
        }

        return (null, null);
    }

    private sealed class Place
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public Uri? Grid { get; set; }
        public bool IsOutside { get; set; }
        public IReadOnlyList<ForecastPeriod>? Periods { get; set; }

        /// <summary>Null when the alerts could not be read.</summary>
        public IReadOnlyList<WeatherAlert>? Alerts { get; set; }

        public DateTimeOffset GridUntil { get; set; }
        public DateTimeOffset ForecastUntil { get; set; }
        public DateTimeOffset AlertsUntil { get; set; }
    }
}
