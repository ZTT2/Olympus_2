using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Services;

/// <summary>
/// The one reader of dates typed in plain words (Q2), for every date field (<c>Controls/DateField</c>). Pure: the day it counts
/// from and the culture are arguments.
/// <list type="bullet">
/// <item><c>today</c>, <c>tomorrow</c> (<c>tom</c>), <c>yesterday</c> (<c>yday</c>), <c>now</c>.</item>
/// <item>A weekday (<c>fri</c>, <c>friday</c>): the coming one, today when it is that day. <c>next fri</c>: the first one after
/// today (so on a Friday it is a week on). <c>last fri</c>: the most recent one before today.</item>
/// <item><c>eom</c> end of this month, <c>eoy</c> end of this year (today when today is it).</item>
/// <item><c>+2w</c>, <c>-3d</c>, <c>+1m</c>, <c>+1y</c>; a bare <c>+5</c> counts days.</item>
/// <item><c>3/1</c>, <c>3.1.</c>, <c>3/1/27</c>: day and month in the order of the culture (month first in en-US, day first in
/// en-GB and de-DE); a pair that is not a date in that order is tried the other way round (13/1 is 13 January in en-US). No
/// year means this year.</item>
/// <item>Anything else the culture itself reads with a month name (<c>mar 3</c>, <c>3 March 2027</c>).</item>
/// </list>
/// </summary>
public static partial class DateWords
{
    private static readonly string[] Days = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    [GeneratedRegex(@"^(?<sign>[+-])\s*(?<n>\d{1,4})\s*(?<unit>[dwmy]?)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Relative();

    [GeneratedRegex(@"^(?<a>\d{1,2})[./\-](?<b>\d{1,2})(?:[./\-](?<y>\d{2}|\d{4}))?\.?$", RegexOptions.CultureInvariant)]
    private static partial Regex Numeric();

    [GeneratedRegex(@"^(?:(?<dir>next|last|this)\s+)?(?<day>[a-z]+)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Weekday();

    /// <summary>Reads <paramref name="text"/> as a date, counting from <paramref name="today"/>. False when it is not one.</summary>
    public static bool TryParse(string? text, DateTime today, CultureInfo culture, out DateTime date)
    {
        date = default;
        var typed = (text ?? "").Trim().ToLowerInvariant();
        today = today.Date;
        if (typed.Length == 0) return false;

        switch (typed)
        {
            case "today" or "now" or "tod":
                date = today;
                return true;
            case "tomorrow" or "tom" or "tmrw":
                date = today.AddDays(1);
                return true;
            case "yesterday" or "yday":
                date = today.AddDays(-1);
                return true;
            case "eom":
                date = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
                return true;
            case "eoy":
                date = new DateTime(today.Year, 12, 31);
                return true;
        }

        if (Relative().Match(typed) is { Success: true } rel)
        {
            var n = int.Parse(rel.Groups["n"].Value, CultureInfo.InvariantCulture) * (rel.Groups["sign"].Value == "-" ? -1 : 1);
            try
            {
                date = rel.Groups["unit"].Value switch
                {
                    "w" => today.AddDays(7 * n),
                    "m" => today.AddMonths(n),
                    "y" => today.AddYears(n),
                    _ => today.AddDays(n),
                };
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        if (Numeric().Match(typed) is { Success: true } num) return TryNumeric(num, today, culture, out date);

        if (Weekday().Match(typed) is { Success: true } wd && TryWeekday(wd.Groups["day"].Value, out var day))
        {
            var ahead = ((int)day - (int)today.DayOfWeek + 7) % 7;
            switch (wd.Groups["dir"].Value)
            {
                case "next":
                    date = today.AddDays(ahead == 0 ? 7 : ahead);
                    break;
                case "last":
                    date = today.AddDays(ahead == 0 ? -7 : ahead - 7);
                    break;
                default:
                    date = today.AddDays(ahead);
                    break;
            }

            return true;
        }

        // Month names and full dates: whatever the culture itself reads, when the text has a letter (a bare number is never a date).
        if (typed.Any(char.IsLetter) &&
            DateTime.TryParse(typed, culture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault, out var parsed))
        {
            // NoCurrentDateDefault gives year 1 when no year was typed: take this year.
            date = parsed.Year == 1 ? SafeDate(today.Year, parsed.Month, parsed.Day) ?? default : parsed.Date;
            return date != default;
        }

        return false;
    }

    private static bool TryWeekday(string word, out DayOfWeek day)
    {
        day = default;
        if (word.Length < 3) return false;
        for (var i = 0; i < Days.Length; i++)
        {
            // "tue", "tues", "tuesday"; "thur", "thurs"; but not "to" or "sat" for "saturday" only when it is a prefix of 3+ letters.
            if (Days[i].StartsWith(word, StringComparison.Ordinal))
            {
                day = (DayOfWeek)i;
                return true;
            }
        }

        return false;
    }

    private static bool TryNumeric(Match match, DateTime today, CultureInfo culture, out DateTime date)
    {
        date = default;
        var a = int.Parse(match.Groups["a"].Value, CultureInfo.InvariantCulture);
        var b = int.Parse(match.Groups["b"].Value, CultureInfo.InvariantCulture);
        var year = today.Year;
        if (match.Groups["y"].Success)
        {
            year = int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture);
            if (match.Groups["y"].Value.Length == 2) year += 2000;
        }

        var (first, second) = DayFirst(culture) ? (a, b) : (b, a);   // (day, month)
        var found = SafeDate(year, second, first) ?? SafeDate(year, first, second);
        if (found is null) return false;
        date = found.Value;
        return true;
    }

    private static DateTime? SafeDate(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new DateTime(year, month, day)
            : null;

    /// <summary>True when the culture writes the day before the month (en-GB, de-DE); false for month first (en-US).</summary>
    public static bool DayFirst(CultureInfo culture)
    {
        var pattern = culture.DateTimeFormat.ShortDatePattern;
        var day = pattern.IndexOf('d');
        var month = pattern.IndexOf('M');
        return day >= 0 && (month < 0 || day < month);
    }

    /// <summary>The date as the field says it understood it: "Friday 20 Nov 2026".</summary>
    public static string Describe(DateTime date, CultureInfo culture) => date.ToString("dddd d MMM yyyy", culture);
}
