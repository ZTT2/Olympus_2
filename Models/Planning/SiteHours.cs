using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Planning;

/// <summary>How a booking sits against the hours of a site or a room (Q35).</summary>
public enum HoursFit
{
    Inside,
    ClosedDay,
    OutsideHours
}

/// <summary>
/// The opening hours read from the free text of a site's access card (<see cref="SiteAccessInfo"/>): "Mon–Fri 8–17, Sat 9–12",
/// "after 17:00", "weekdays 8 am to 5 pm; closed Fri". Days that a text with named days leaves out are closed; a text that names only
/// closed days says nothing about the others. Text that can't be read gives null, and no warning ever comes of it: the
/// booking warning must not guess. Pure.
/// </summary>
public sealed partial class SiteHours
{
    private readonly Dictionary<DayOfWeek, List<(TimeSpan From, TimeSpan To)>> _open = new();
    private readonly HashSet<DayOfWeek> _closed = new();
    private bool _namesOpenDays;

    private static readonly TimeSpan Midnight = TimeSpan.FromHours(24);
    private static readonly DayOfWeek[] Week =
        { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };

    private SiteHours(string text) => Text = text;

    /// <summary>The text as it was written, on one line, for the warning.</summary>
    public string Text { get; }

    [GeneratedRegex(@"(?<day>\b(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*\b)|(?<set>\b(?:weekdays?|weekends?|daily|every day)\b)|(?<closed>\b(?:closed|no|not|except)\b)" +
                    @"|(?<after>\b(?:after|from)\b)|(?<before>\b(?:before|until|till|by)\b)|(?<noon>\b(?:noon|midday|midnight)\b)" +
                    @"|(?<!\d)(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?\s*(?<ap>[ap]\.?m\b\.?)?(?![\d])|(?<dash>[-–—]|\b(?:to|through|thru)\b)|(?<word>[a-z]{2,})",
        RegexOptions.IgnoreCase)]
    private static partial Regex Token();

    /// <summary>Reads the hours; null when the text holds none that can be read for certain.</summary>
    public static SiteHours? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var hours = new SiteHours(string.Join("; ", text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        var pending = new List<DayOfWeek>();   // "Mon, Wed 8-12": the days before the clause with the times
        foreach (var clause in text.Split(new[] { '\n', ';', ',', '/', '&' }, StringSplitOptions.RemoveEmptyEntries)) hours.ReadClause(clause, pending);
        foreach (var day in pending) hours.Open(day, TimeSpan.Zero, Midnight);
        if (pending.Count > 0) hours._namesOpenDays = true;
        return hours._open.Count == 0 && hours._closed.Count == 0 ? null : hours;
    }

    private void ReadClause(string clause, List<DayOfWeek> pending)
    {
        var tokens = Token().Matches(clause).ToList();
        var closedAt = tokens.FindIndex(t => t.Groups["closed"].Success);
        var openPart = closedAt < 0 ? tokens : tokens.Take(closedAt).ToList();
        if (closedAt >= 0)
        {
            // "closed Fri", "except weekends": the days after the word. "Fri closed": the days before it.
            var after = Days(tokens.Skip(closedAt + 1).ToList());
            if (after.Count == 0)
            {
                after = Days(openPart);
                openPart = new List<Match>();
                foreach (var day in pending) _closed.Add(day);
                pending.Clear();
            }

            foreach (var day in after) _closed.Add(day);
        }

        var days = Days(openPart);
        var windows = Windows(openPart);
        var hasWords = openPart.Any(t => t.Groups["word"].Success);
        if (windows.Count == 0)
        {
            // A clause of days only waits for the next clause's times; with other words ("Mon ask for Jane") it says nothing.
            if (days.Count > 0 && !hasWords) pending.AddRange(days);
            return;
        }

        // "lunch 12-13" without a day is not an opening time.
        if (hasWords && days.Count == 0 && pending.Count == 0) return;
        days.AddRange(pending);
        pending.Clear();
        if (days.Count > 0) _namesOpenDays = true;
        foreach (var day in days.Count > 0 ? days.Distinct() : Week)
            foreach (var (from, to) in windows)
                Open(day, from, to);
    }

    private void Open(DayOfWeek day, TimeSpan from, TimeSpan to)
    {
        if (!_open.TryGetValue(day, out var list)) _open[day] = list = new List<(TimeSpan, TimeSpan)>();
        if (to <= from)   // overnight: "22:00-06:00"
        {
            list.Add((from, Midnight));
            list.Add((TimeSpan.Zero, to));
        }
        else list.Add((from, to));
    }

    private static List<DayOfWeek> Days(IReadOnlyList<Match> tokens)
    {
        var days = new List<DayOfWeek>();
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Groups["set"] is { Success: true } set)
            {
                var word = set.Value.ToLowerInvariant();
                days.AddRange(word.StartsWith("weekd", StringComparison.Ordinal) ? Week.Take(5) : word.StartsWith("weeke", StringComparison.Ordinal) ? Week.Skip(5) : Week);
            }
            else if (DayOf(tokens[i]) is { } first)
            {
                if (i + 2 < tokens.Count && tokens[i + 1].Groups["dash"].Success && DayOf(tokens[i + 2]) is { } last)
                {
                    for (var at = Array.IndexOf(Week, first); ; at = (at + 1) % 7)
                    {
                        days.Add(Week[at]);
                        if (Week[at] == last) break;
                    }

                    i += 2;
                }
                else days.Add(first);
            }
        }

        return days;
    }

    private static DayOfWeek? DayOf(Match token) => token.Groups["day"] is { Success: true } d
        ? d.Value[..3].ToLowerInvariant() switch
        {
            "mon" => DayOfWeek.Monday, "tue" => DayOfWeek.Tuesday, "wed" => DayOfWeek.Wednesday, "thu" => DayOfWeek.Thursday,
            "fri" => DayOfWeek.Friday, "sat" => DayOfWeek.Saturday, _ => DayOfWeek.Sunday
        }
        : null;

    private readonly record struct Clock(TimeSpan Time, bool IsExact, bool IsHalfDay);

    private static Clock? TimeOf(Match token)
    {
        if (token.Groups["noon"] is { Success: true } noon)
            return new Clock(noon.Value.Equals("midnight", StringComparison.OrdinalIgnoreCase) ? Midnight : TimeSpan.FromHours(12), true, true);
        if (!token.Groups["h"].Success) return null;
        var hour = int.Parse(token.Groups["h"].Value, CultureInfo.InvariantCulture);
        var minute = token.Groups["m"].Success ? int.Parse(token.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
        var half = token.Groups["ap"].Success;
        if (half)
        {
            if (hour is 0 or > 12) return null;
            hour = hour % 12 + (token.Groups["ap"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? 12 : 0);
        }

        if (hour > 24 || minute > 59 || (hour == 24 && minute > 0)) return null;
        return new Clock(new TimeSpan(hour, minute, 0), half || token.Groups["m"].Success && (hour >= 13 || token.Groups["h"].Value.StartsWith('0')), half);
    }

    private static List<(TimeSpan From, TimeSpan To)> Windows(IReadOnlyList<Match> tokens)
    {
        var windows = new List<(TimeSpan, TimeSpan)>();
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Groups["before"].Success && i + 1 < tokens.Count && TimeOf(tokens[i + 1]) is { } until)
            {
                windows.Add((TimeSpan.Zero, Afternoon(until)));
                i++;
                continue;
            }

            var start = i;
            var after = tokens[i].Groups["after"].Success;
            if (after) start++;
            if (start >= tokens.Count || TimeOf(tokens[start]) is not { } from) continue;
            // "8-17", "8 to 5", "from 8 until 17"
            if (start + 2 < tokens.Count && (tokens[start + 1].Groups["dash"].Success || tokens[start + 1].Groups["before"].Success) && TimeOf(tokens[start + 2]) is { } to)
            {
                windows.Add(Pair(from, to));
                i = start + 2;
            }
            else if (after)
            {
                windows.Add((Afternoon(from), Midnight));
                i = start;
            }
        }

        return windows;
    }

    /// <summary>A lone "5" after "after" or "until" is 17:00; "05:00" and "5 am" are as written.</summary>
    private static TimeSpan Afternoon(Clock c) => !c.IsExact && c.Time < TimeSpan.FromHours(7) ? c.Time + TimeSpan.FromHours(12) : c.Time;

    private static (TimeSpan From, TimeSpan To) Pair(Clock from, Clock to)
    {
        var (a, b) = (from.Time, to.Time);
        var noon = TimeSpan.FromHours(12);
        if (!from.IsExact && to.IsHalfDay && b > noon && a < noon && a + noon < b && a < TimeSpan.FromHours(7)) a += noon;   // "1-5 pm"
        if (!to.IsExact && b <= a && b + noon > a && b < noon) b += noon;                                                // "8-5"
        else if (!from.IsExact && !to.IsExact && a < TimeSpan.FromHours(6) && b < TimeSpan.FromHours(8)) (a, b) = (a + noon, b + noon);   // "1-5"
        return (a, b);
    }

    /// <summary>True when the site is closed the whole <paramref name="day"/>.</summary>
    public bool IsClosedOn(DateTime day) =>
        _closed.Contains(day.DayOfWeek) || (_namesOpenDays && !_open.ContainsKey(day.DayOfWeek));

    /// <summary>
    /// How a booking fits. An all-day booking, or one over several days, is judged by its days only: a closed day is named by
    /// <paramref name="day"/>. A booking on one day with times must lie inside one window.
    /// </summary>
    public HoursFit Fit(DateTime start, DateTime end, bool allDay, out DateTime day)
    {
        var last = end > start && end.TimeOfDay == TimeSpan.Zero ? end.Date.AddDays(-1) : end.Date;
        for (day = start.Date; day <= last; day = day.AddDays(1))
            if (IsClosedOn(day)) return HoursFit.ClosedDay;
        day = start.Date;
        if (allDay || last != start.Date || !_open.TryGetValue(start.DayOfWeek, out var windows)) return HoursFit.Inside;
        var (from, to) = (start.TimeOfDay, end - start.Date);
        return Merge(windows).Any(w => from >= w.From && to <= w.To) ? HoursFit.Inside : HoursFit.OutsideHours;
    }

    private static IEnumerable<(TimeSpan From, TimeSpan To)> Merge(IEnumerable<(TimeSpan From, TimeSpan To)> windows)
    {
        (TimeSpan From, TimeSpan To)? open = null;
        foreach (var w in windows.OrderBy(w => w.From))
        {
            if (open is not { } o) open = w;
            else if (w.From <= o.To) open = (o.From, w.To > o.To ? w.To : o.To);
            else
            {
                yield return o;
                open = w;
            }
        }

        if (open is { } rest) yield return rest;
    }
}
