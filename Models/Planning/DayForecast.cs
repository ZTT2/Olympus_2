using System;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Audit;
using Olympus_2.Data;

namespace Olympus_2.Models.Planning;

/// <summary>One day's weather at a place (glossary: visit forecast, Q67), as Open-Meteo gives it: the WMO weather code and the day's numbers.</summary>
public sealed record DayForecast(DateTime Day, int Code, double MaxC, double MinC, double RainMm, double SnowCm, double GustKmh)
{
    /// <summary>Gusts from this speed are a storm (Beaufort 9).</summary>
    public const double StormGustKmh = 75;

    /// <summary>"Snow", "Ice" or "Storm" when travel may be hard; null on an ordinary day.</summary>
    public string? Hazard =>
        Code is 56 or 57 or 66 or 67 || MinC <= 0 && RainMm >= 1 && SnowCm < 1 ? "Ice"
        : Code is >= 71 and <= 77 or 85 or 86 || SnowCm >= 1 ? "Snow"
        : Code >= 95 || GustKmh >= StormGustKmh ? "Storm"
        : null;

    public bool IsWarning => Hazard is not null;

    /// <summary>The sky in a word or two, from the WMO code.</summary>
    public string Sky => Code switch
    {
        0 => "Clear", 1 => "Mostly clear", 2 => "Partly cloudy", 3 => "Cloudy", 45 or 48 => "Fog",
        >= 51 and <= 55 => "Drizzle", 56 or 57 => "Freezing drizzle", >= 61 and <= 65 => "Rain", 66 or 67 => "Freezing rain",
        >= 71 and <= 77 => "Snow", >= 80 and <= 82 => "Showers", 85 or 86 => "Snow showers", >= 95 => "Thunderstorm", _ => "Weather"
    };

    /// <summary>"Snow, 8 cm · -6 to 1 °C · gusts 80 km/h", in the units of the computer's region.</summary>
    public string Text(bool metric)
    {
        var sky = SnowCm >= 0.5 ? $"{Sky}, {(metric ? $"{Num(SnowCm)} cm snow" : $"{Num(SnowCm / 2.54)} in snow")}" : Sky;
        var temperature = metric ? $"{Num(MinC)} to {Num(MaxC)} °C" : $"{Num(F(MinC))} to {Num(F(MaxC))} °F";
        var gusts = GustKmh < 50 ? null : metric ? $"gusts {Num(GustKmh)} km/h" : $"gusts {Num(GustKmh / 1.609344)} mph";
        return string.Join(" · ", new[] { sky, temperature, gusts }.Where(t => t is not null));
    }

    private static double F(double c) => c * 9 / 5 + 32;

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
