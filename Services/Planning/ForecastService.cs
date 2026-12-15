using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Planning;
using Olympus_2.Services.Maps;

namespace Olympus_2.Services.Planning;

/// <summary>
/// The weather at a place for the next days from Open-Meteo (no key, no account; Q67). The only thing sent is the place rounded to one
/// decimal (about 11 km), with the generic <see cref="OsmHttp.UserAgent"/>. An answer is kept for an hour and a failure for ten minutes,
/// in memory only; offline it answers null and says nothing. Callers check <see cref="VisitForecastSetting.IsOn"/> first.
/// </summary>
public sealed class ForecastService
{
    public const string Attribution = "Weather data by Open-Meteo.com";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6), Keep = TimeSpan.FromHours(1), KeepFailure = TimeSpan.FromMinutes(10);

    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<(double, double), (DateTimeOffset Until, IReadOnlyList<DayForecast>? Days)> _cache = new();

    /// <param name="handler">For tests: answers instead of the network.</param>
    /// <param name="clock">For tests: the time the kept answers run out.</param>
    public ForecastService(HttpMessageHandler? handler = null, TimeProvider? clock = null)
    {
        _http = OsmHttp.Create(handler, Timeout);
        _clock = clock ?? TimeProvider.System;
    }

    private static ForecastService _app = new();

    /// <summary>The app's service; tests and the screenshot harness put their own here.</summary>
    public static ForecastService ForApp
    {
        get => _app;
        internal set => _app = value;
    }

    /// <summary>The place as it is sent: one decimal.</summary>
    public static (double Latitude, double Longitude) Rounded(double latitude, double longitude) => (Math.Round(latitude, 1), Math.Round(longitude, 1));

    public static string UrlFor(double latitude, double longitude)
    {
        var (lat, lon) = Rounded(latitude, longitude);
        return string.Create(CultureInfo.InvariantCulture, $"https://api.open-meteo.com/v1/forecast?latitude={lat:0.0}&longitude={lon:0.0}") +
               "&daily=weather_code,temperature_2m_max,temperature_2m_min,rain_sum,snowfall_sum,wind_gusts_10m_max&timezone=auto&forecast_days=" +
               (VisitForecastSetting.DaysAhead + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The days of an Open-Meteo answer; empty when it can't be read. A day without a weather code or temperatures is left out.</summary>
    public static IReadOnlyList<DayForecast> Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("daily", out var daily)
                || daily.ValueKind != JsonValueKind.Object || !daily.TryGetProperty("time", out var times) || times.ValueKind != JsonValueKind.Array)
                return Array.Empty<DayForecast>();
            var days = new List<DayForecast>();
            for (var i = 0; i < times.GetArrayLength(); i++)
            {
                if (times[i].ValueKind != JsonValueKind.String
                    || !DateTime.TryParseExact(times[i].GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                if (Number(daily, "weather_code", i) is not { } code || Number(daily, "temperature_2m_max", i) is not { } max
                    || Number(daily, "temperature_2m_min", i) is not { } min) continue;
                days.Add(new DayForecast(day, (int)code, max, min, Number(daily, "rain_sum", i) ?? 0, Number(daily, "snowfall_sum", i) ?? 0,
                    Number(daily, "wind_gusts_10m_max", i) ?? 0));
            }

            return days;
        }
        catch (JsonException)
        {
            return Array.Empty<DayForecast>();
        }
    }

    private static double? Number(JsonElement daily, string name, int index) =>
        daily.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array && index < list.GetArrayLength()
        && list[index].ValueKind == JsonValueKind.Number ? list[index].GetDouble() : null;

    /// <summary>The place's weather on <paramref name="day"/>; null when offline, refused or too far ahead.</summary>
    public async Task<DayForecast?> ForDayAsync(double latitude, double longitude, DateTime day, CancellationToken ct = default)
    {
        var place = Rounded(latitude, longitude);
        if (!_cache.TryGetValue(place, out var kept) || kept.Until <= _clock.GetUtcNow())
        {
            IReadOnlyList<DayForecast>? days = null;
            try
            {
                days = Parse(await _http.GetStringAsync(UrlFor(latitude, longitude), ct).ConfigureAwait(false));
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                LogService.Info($"The visit forecast was not read: {e.GetType().Name}");
            }

            if (days is { Count: 0 }) days = null;
            _cache[place] = kept = (_clock.GetUtcNow() + (days is null ? KeepFailure : Keep), days);
        }

        return kept.Days?.FirstOrDefault(d => d.Day.Date == day.Date);
    }
}
