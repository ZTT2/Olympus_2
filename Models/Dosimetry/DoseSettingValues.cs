using System.Globalization;
using Olympus_2.Data;

namespace Olympus_2.Models.Dosimetry;

/// <summary>Reads and saves the numbers and words of the CT dose views in <c>AppSettings</c> (B5.15, B5.16, B5.20); a blank value brings the built-in one back.</summary>
internal static class DoseSettingValues
{
    public static double Number(string key, double fallback) =>
        double.TryParse(AppSettings.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : fallback;

    /// <summary>The saved number; null when the setting holds "off" (a criterion turned off), the fallback when nothing is saved.</summary>
    public static double? NumberOrOff(string key, double? fallback)
    {
        var text = AppSettings.Get(key)?.Trim();
        if (string.IsNullOrEmpty(text)) return fallback;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v > 0 ? v : null;
    }

    public static void Save(string key, string? value)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        if (string.IsNullOrWhiteSpace(value)) AppSettings.Remove(connection, key);
        else AppSettings.Set(connection, key, value.Trim());
    }

    public static void Save(string key, double? value) => Save(key, value is { } v ? v.ToString("0.###", CultureInfo.InvariantCulture) : "off");
}
