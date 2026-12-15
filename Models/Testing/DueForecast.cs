using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>One group's share of a forecast month: its units due and their estimated hours.</summary>
public sealed record ForecastShare(string Group, int Units, double Hours);

/// <summary>One month of a due forecast: the first day of the month and each group's share, biggest first.</summary>
public sealed record ForecastMonth(DateTime Month, IReadOnlyList<ForecastShare> Shares)
{
    public int Units => Shares.Sum(s => s.Units);

    public double Hours => Shares.Sum(s => s.Hours);

    /// <summary>"Mar 2027".</summary>
    public string MonthText => Month.ToString("MMM yyyy", CultureInfo.CurrentCulture);
}

/// <summary>
/// The due forecast (shared block #12; EQM.07 first, then the Site Workspace and the Dashboard): the tests due in each of the next
/// months, grouped by any key (primary physicist, site), with hours estimated from past tests. A unit with a 3-month interval comes
/// back each quarter; an overdue or never-tested unit counts in the first month (it is due now). Units out of service, retired or
/// not scheduled are left out. Pure apart from <see cref="LoadHoursByModality"/>.
/// </summary>
public static class DueForecast
{
    /// <summary>A test's hours when no past test of the modality has a usable length: by modality family.</summary>
    public static double StandardHours(string? modality)
    {
        var m = Modalities.Normalize(modality) ?? string.Empty;
        if (m is Modalities.CT or Modalities.MRI || m.StartsWith("Nuclear", StringComparison.Ordinal)) return 4;
        if (m.StartsWith("Mammography", StringComparison.Ordinal) || m.StartsWith("Fluoroscopy", StringComparison.Ordinal)) return 3;
        if (m.StartsWith("Dental", StringComparison.Ordinal)) return 1;
        return 2;
    }

    /// <summary>
    /// The forecast for <paramref name="months"/> months from the month of <paramref name="today"/>: every month listed, even empty
    /// ones. <paramref name="group"/> names a unit's group; <paramref name="hours"/> estimates one test of it (default
    /// <see cref="StandardHours"/>).
    /// </summary>
    public static IReadOnlyList<ForecastMonth> Build(IEnumerable<DueItem> items, Func<DueItem, string> group, DateTime today,
        int months = 12, Func<DueItem, double>? hours = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(group);
        hours ??= i => StandardHours(i.Unit.Modality);
        var first = new DateTime(today.Year, today.Month, 1);
        var end = first.AddMonths(months);
        var hits = new List<(DateTime Month, string Group, double Hours)>();
        foreach (var item in items)
        {
            if (item.State is DueState.Retired or DueState.NotScheduled || !item.Unit.IsInService) continue;
            if (item.IntervalMonths is not > 0 && item.State != DueState.NeverTested) continue;
            var due = item.State == DueState.NeverTested || item.NextDue is null || item.NextDue < first ? first : item.NextDue.Value;
            var name = group(item);
            var h = hours(item);
            var step = item.IntervalMonths is > 0 and var interval ? interval : 0;
            while (due < end)
            {
                hits.Add((new DateTime(due.Year, due.Month, 1), name, h));
                if (step == 0) break;
                due = due.AddMonths(step);
            }
        }

        return Enumerable.Range(0, months).Select(i => first.AddMonths(i)).Select(month => new ForecastMonth(month,
            hits.Where(h => h.Month == month).GroupBy(h => h.Group, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new ForecastShare(g.First().Group, g.Count(), g.Sum(h => h.Hours)))
                .OrderByDescending(s => s.Hours).ThenBy(s => s.Group, StringComparer.CurrentCultureIgnoreCase).ToList())).ToList();
    }

    /// <summary>
    /// Hours of past tests by modality: the mean time from a session's creation to its last change, counting only sessions both
    /// stamped with a time on the same day and between a quarter of an hour and ten hours long (others are entered later or left
    /// open). Modalities without such sessions are not in the result.
    /// </summary>
    public static IReadOnlyDictionary<string, double> HoursByModality(IEnumerable<(string? Modality, DateTime? Created, DateTime? Modified)> sessions)
    {
        var lengths = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (modality, created, modified) in sessions)
        {
            if (Modalities.Normalize(modality) is not { } m || created is not { } c || modified is not { } d) continue;
            if (c.Date != d.Date || c.TimeOfDay == TimeSpan.Zero) continue;
            var h = (d - c).TotalHours;
            if (h is < 0.25 or > 10) continue;
            (lengths.TryGetValue(m, out var list) ? list : lengths[m] = []).Add(h);
        }
        return lengths.ToDictionary(p => p.Key, p => Math.Round(p.Value.Average(), 1), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Reads the past sessions' lengths by modality (<see cref="HoursByModality"/>).</summary>
    public static IReadOnlyDictionary<string, double> LoadHoursByModality() =>
        HoursByModality(Db.Query("""
                                 SELECT u.Modality, s.CreatedDate, s.ModifiedDate
                                 FROM TestSessions s JOIN Units u ON u.ID = s.UnitID
                                 WHERE s.Status <> 'Imported' AND s.CreatedDate IS NOT NULL AND s.ModifiedDate IS NOT NULL
                                 """, r => (r.Str(0), r.Date(1), r.Date(2))));
}
