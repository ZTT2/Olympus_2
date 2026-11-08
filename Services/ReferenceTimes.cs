using System;
using System.Globalization;

namespace Olympus_2.Services;

/// <summary>
/// The optional time of day that goes with a check source's reference date and a verification's survey date
/// (decay to the hour). A time is local wall-clock time; null means "not recorded".
/// </summary>
public static class ReferenceTimes
{
    /// <summary>Shown when a short-lived nuclide has no reference time or survey time to correct the decay to the hour.</summary>
    public const string DayOnlyWarning =
        "Decay corrected to the day only: record the source reference time and the survey time for this short-lived nuclide";

    /// <summary>The date at the given time of day; the date as it is when there is no time.</summary>
    public static DateTime Combine(DateTime date, TimeSpan? time) => time is { } t ? date.Date + t : date;

    /// <summary>True for 00:00 to 23:59 (whole minutes are not required, but a day or more is not a time of day).</summary>
    public static bool IsValid(TimeSpan? time) => time is null || (time.Value >= TimeSpan.Zero && time.Value < TimeSpan.FromDays(1));

    /// <summary>"HH:mm", or null when there is no time.</summary>
    public static string? Text(TimeSpan? time) =>
        time is { } t ? new DateTime(1, 1, 1).Add(t).ToString("HH:mm", CultureInfo.InvariantCulture) : null;

    /// <summary>Reads "HH:mm" (as stored); anything else is null.</summary>
    public static TimeSpan? Parse(string? text) =>
        !string.IsNullOrWhiteSpace(text) && TimeSpan.TryParseExact(text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var t) ? t : null;

    /// <summary>
    /// <see cref="DayOnlyWarning"/> when the nuclide is short-lived, the source has a reference date and the reference
    /// time or the survey time is missing; otherwise null.
    /// </summary>
    public static string? DayOnlyProblem(string? nuclide, DateTime? referenceDate, TimeSpan? referenceTime, TimeSpan? surveyTime) =>
        referenceDate is not null && (referenceTime is null || surveyTime is null) &&
        RadionuclideDataService.Get(nuclide) is { IsShortLived: true }
            ? DayOnlyWarning
            : null;
}
