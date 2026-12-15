using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus_2.Models.Planning;

namespace Olympus_2.Services.Planning;

/// <summary>Reads the answers of api.weather.gov (GeoJSON, Q67). What can't be read is left out; text that is no such answer gives null.</summary>
public static class WeatherGov
{
    /// <summary>The forecast address of a <c>/points</c> answer.</summary>
    public static Uri? ForecastAddress(string json) =>
        Read(json, root => Properties(root) is { } p && Text(p, "forecast") is { } text && Uri.TryCreate(text, UriKind.Absolute, out var address) ? address : null);

    /// <summary>The day and night periods of a <c>/gridpoints/…/forecast</c> answer, in the place's own time.</summary>
    public static IReadOnlyList<ForecastPeriod>? Periods(string json) => Read(json, root =>
        Properties(root) is { } p && p.TryGetProperty("periods", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(Period).OfType<ForecastPeriod>().ToList()
            : null);

    private static ForecastPeriod? Period(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || Time(e, "startTime") is not { } start || Time(e, "endTime") is not { } end
            || Text(e, "shortForecast") is not { Length: > 0 } sky) return null;
        double? temperature = e.TryGetProperty("temperature", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDouble() : null;
        if (Text(e, "temperatureUnit") == "C") temperature = temperature * 9 / 5 + 32;
        return new ForecastPeriod(start, end, sky.Length > 120 ? sky[..120] : sky, temperature, ForecastPeriod.GustIn(Text(e, "detailedForecast")));
    }

    /// <summary>The alerts of an <c>/alerts/active</c> answer: real ones only, no tests, drafts or cancellations. Null when it is no list of alerts.</summary>
    public static IReadOnlyList<WeatherAlert>? Alerts(string json) => Read(json, root =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("features", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(Alert).OfType<WeatherAlert>().ToList()
            : null);

    private static WeatherAlert? Alert(JsonElement feature)
    {
        if (Properties(feature) is not { } p || Text(p, "event") is not { Length: > 0 and <= 80 } name) return null;
        if (Text(p, "status") != "Actual" || Text(p, "messageType") == "Cancel") return null;
        return new WeatherAlert(name, Time(p, "onset") ?? Time(p, "effective"), Time(p, "ends") ?? Time(p, "expires"));
    }

    private static T? Read<T>(string json, Func<JsonElement, T?> read) where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return read(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Properties(JsonElement e) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty("properties", out var p) && p.ValueKind == JsonValueKind.Object ? p : null;

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateTimeOffset? Time(JsonElement e, string name) =>
        DateTimeOffset.TryParse(Text(e, name), CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
}
