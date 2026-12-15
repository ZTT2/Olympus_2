using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Audit;
using Olympus_2.Data;

namespace Olympus_2.Models.Planning;

/// <summary>One day or night of a National Weather Service forecast, with its times in the place's own time.</summary>
public sealed partial record ForecastPeriod(DateTimeOffset Start, DateTimeOffset End, string Sky, double? TemperatureF, int GustMph)
{
    private static readonly string[] IceWords = { "Freezing Rain", "Freezing Drizzle", "Freezing Fog", "Sleet", "Wintry Mix", "Ice Pellets", "Ice Storm" };

    [GeneratedRegex(@"gusts? (?:as high as|up to) (\d{1,3}) mph", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Gusts();

    /// <summary>The strongest gust that a forecast text names, in mph; 0 when it names none.</summary>
    public static int GustIn(string? text) =>
        Gusts().Matches(text ?? string.Empty).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();

    /// <summary>
    /// "Ice", "Snow" or "Storm" when the short text or the gusts say that travel may be hard; null on an ordinary day. A part that is
    /// only a slight, isolated or scattered chance says nothing, and thunderstorms count from "likely".
    /// </summary>
    public string? Hazard
    {
        get
        {
            var parts = Sky.Split(" then ", StringSplitOptions.TrimEntries)
                .Where(p => !Has(p, "Slight Chance") && !Has(p, "Isolated") && !Has(p, "Scattered")).ToList();
            if (parts.Any(p => IceWords.Any(w => Has(p, w)))) return "Ice";
            if (parts.Any(p => Has(p, "Snow") || Has(p, "Blizzard"))) return "Snow";
            return GustMph >= DayForecast.StormGustMph || parts.Any(p => Has(p, "Thunderstorm") && !Has(p, "Chance")) ? "Storm" : null;
        }
    }

    private static bool Has(string text, string words) => text.Contains(words, StringComparison.OrdinalIgnoreCase);
}

/// <summary>An alert of the National Weather Service for a place, with the time it is for (open when the service names no time).</summary>
public sealed record WeatherAlert(string Event, DateTimeOffset? From, DateTimeOffset? Until)
{
    private static readonly Dictionary<string, string> Hazards = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ice Storm Warning"] = "Ice",
        ["Blizzard Warning"] = "Snow", ["Snow Squall Warning"] = "Snow", ["Lake Effect Snow Warning"] = "Snow",
        ["Winter Storm Warning"] = "Winter weather", ["Winter Storm Watch"] = "Winter weather", ["Winter Weather Advisory"] = "Winter weather",
        ["High Wind Warning"] = "Storm", ["High Wind Watch"] = "Storm", ["Extreme Wind Warning"] = "Storm",
        ["Severe Thunderstorm Warning"] = "Storm", ["Severe Thunderstorm Watch"] = "Storm", ["Tornado Warning"] = "Storm", ["Tornado Watch"] = "Storm",
        ["Hurricane Warning"] = "Storm", ["Hurricane Watch"] = "Storm", ["Tropical Storm Warning"] = "Storm", ["Tropical Storm Watch"] = "Storm",
        ["Typhoon Warning"] = "Storm", ["Typhoon Watch"] = "Storm"
    };

    /// <summary>What the alert means for travel; null for the events that are no reason to move a visit (heat, beach, marine, air quality…).</summary>
    public string? Hazard => Hazards.GetValueOrDefault(Event);

    public bool Covers(DateTime day) => (From is not { } from || from.Date <= day.Date) && (Until is not { } until || until.DateTime > day.Date);
}

/// <summary>
/// One day's weather at a place (glossary: visit forecast, Q67) from the National Weather Service: the sky in its words, the
/// temperatures from the night before to the day, the strongest gust, and the alerts that matter for travel.
/// </summary>
/// <param name="AlertsRead">False when the alerts could not be read: then nothing may say that there is no warning.</param>
public sealed record DayForecast(DateTime Day, string? Sky, double? MinF, double? MaxF, int GustMph, string? Hazard, IReadOnlyList<string> Alerts, bool AlertsRead)
{
    /// <summary>Gusts from this speed are a storm (Beaufort 9).</summary>
    public const int StormGustMph = 47;

    public bool IsWarning => Hazard is not null;

    /// <summary>"Snow", "No warning", or "Alerts not read" when a warning may be missing.</summary>
    public string PillText => Hazard ?? (AlertsRead ? "No warning" : "Alerts not read");

    /// <summary>
    /// The day put together from the periods that touch it up to 18:00 (the night before and the day; later on the day itself, the
    /// evening) and the alerts for it (<paramref name="alerts"/> null: they could not be read). Null when neither says anything.
    /// </summary>
    public static DayForecast? For(DateTime day, IReadOnlyList<ForecastPeriod> periods, IReadOnlyList<WeatherAlert>? alerts)
    {
        var morning = day.Date;
        var mine = periods.Where(p => p.Start.DateTime < morning.AddHours(18) && p.End.DateTime > morning).ToList();
        if (mine.Count == 0) mine = periods.Where(p => p.Start.Date == morning).Take(1).ToList();
        var warnings = (alerts ?? Array.Empty<WeatherAlert>()).Where(a => a.Hazard is not null && a.Covers(day)).ToList();
        if (mine.Count == 0 && warnings.Count == 0) return null;

        var hazards = mine.Select(p => p.Hazard).OfType<string>().ToList();
        var temperatures = mine.Select(p => p.TemperatureF).OfType<double>().ToList();
        var sky = mine.LastOrDefault();
        var night = sky is { Hazard: null } ? mine.FirstOrDefault(p => p.Hazard is not null) : null;   // the warning is for the night before
        return new DayForecast(morning, night is null ? sky?.Sky : $"{night.Sky} the night before, then {sky!.Sky}",
            temperatures.Count == 0 ? null : temperatures.Min(), temperatures.Count == 0 ? null : temperatures.Max(),
            mine.Select(p => p.GustMph).DefaultIfEmpty(0).Max(),
            warnings.FirstOrDefault()?.Hazard ?? new[] { "Ice", "Snow", "Storm" }.FirstOrDefault(hazards.Contains),
            warnings.Select(a => a.Event).Distinct().ToList(), alerts is not null);
    }

    /// <summary>"Winter Storm Warning · Snow Likely · 17 to 30 °F · gusts 50 mph", in the units of the computer's region.</summary>
    public string Text(bool metric)
    {
        string? temperature = null;
        if (MinF is { } min && MaxF is { } max)
        {
            var (low, high) = metric ? (Num(C(min)), Num(C(max))) : (Num(min), Num(max));
            temperature = (low == high ? low : $"{low} to {high}") + (metric ? " °C" : " °F");
        }

        var gusts = GustMph < 30 ? null : metric ? $"gusts {Num(GustMph * 1.609344)} km/h" : $"gusts {Num(GustMph)} mph";
        return string.Join(" · ", Alerts.Concat(new[] { Sky, temperature, gusts }).Where(t => !string.IsNullOrEmpty(t)));
    }

    private static double C(double f) => (f - 32) * 5 / 9;

    private static string Num(double value)
    {
        var rounded = Math.Round(value);
        return (rounded == 0 ? 0 : rounded).ToString("0", CultureInfo.CurrentCulture);   // never "-0"
    }
}

/// <summary>The practice's switch for the visit forecast (Q67): off until an administrator turns it on (synced, audited).</summary>
public static class VisitForecastSetting
{
    public const string Key = "VisitForecastEnabled";

    /// <summary>Visits from today to this many days ahead have a forecast.</summary>
    public const int DaysAhead = 3;

    public static bool IsOn => AppSettings.Get(Key) == "1";

    public static void Save(bool on)
    {
        ClientAccess.EnsureAdministrator("Only administrators can change the visit forecast setting.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = AppSettings.Get(transaction, Key) == "1" ? "On" : "Off";
        AppSettings.Set(transaction, Key, on ? "1" : "0");
        AuditTrail.RecordChanges(transaction, "AppSettings", Key, new (string, string?, string?)[] { ("Visit forecast", before, on ? "On" : "Off") });
        transaction.Commit();
    }
}
