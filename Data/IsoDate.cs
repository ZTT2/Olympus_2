using System;
using System.Globalization;

namespace Olympus_2.Data;

/// <summary>The one day format used in storage and file names: yyyy-MM-dd, whatever the current culture.</summary>
public static class IsoDate
{
    public const string DayFormat = "yyyy-MM-dd";

    public static string ToIsoDay(this DateTime day) => day.ToString(DayFormat, CultureInfo.InvariantCulture);

    /// <summary>Reads a yyyy-MM-dd day; anything else is null.</summary>
    public static DateTime? ParseIsoDay(string? text) =>
        DateTime.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
