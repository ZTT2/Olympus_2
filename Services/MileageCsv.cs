using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// The Mileage Export's CSV file (same quoting as <see cref="CsvWriter"/>, same layout as <see cref="BillingCsv"/>): one row per site
/// visit with travel recorded, then, after a blank line, the miles and travel time per month.
/// </summary>
public static class MileageCsv
{
    public static readonly string[] Headers =
        { "Visit date", "Site", "Start odometer", "End odometer", "Miles", "Travel time (minutes)", "Notes", "Recorded by" };

    public static readonly string[] SummaryHeaders = { "Month", "Visits", "Miles", "Travel time (minutes)" };

    public const string SummaryTitle = "Summary: miles and travel time per month";

    public static string Build(IReadOnlyCollection<VisitTravelEntry> rows)
    {
        var builder = new StringBuilder(CsvWriter.Build(Headers, rows.Select(r => new string?[]
        {
            r.VisitDate.ToIsoDay(), r.SiteName, Number(r.StartOdometer), Number(r.EndOdometer), Number(r.Miles), Whole(r.TravelMinutes), r.Notes, r.RecordedBy
        })));
        builder.AppendLine();
        builder.AppendLine(CsvWriter.Field(SummaryTitle));
        builder.Append(CsvWriter.Build(SummaryHeaders, Summary(rows).Select(s => new string?[]
        {
            s.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), Whole(s.Visits), Number(s.Miles), Whole(s.Minutes)
        })));
        return builder.ToString();
    }

    /// <summary>Visits, miles and travel minutes per month, in month order (a visit without miles or time counts as 0).</summary>
    public static List<(DateTime Month, int Visits, double Miles, int Minutes)> Summary(IEnumerable<VisitTravelEntry> rows) =>
        rows.GroupBy(r => new DateTime(r.VisitDate.Year, r.VisitDate.Month, 1))
            .Select(g => (g.Key, g.Count(), Math.Round(g.Sum(r => r.Miles ?? 0), 1), g.Sum(r => r.TravelMinutes ?? 0)))
            .OrderBy(s => s.Item1)
            .ToList();

    /// <summary>"Mileage 2026-01 to 2026-03.csv" (one month: "Mileage 2026-03.csv").</summary>
    public static string FileName(DateTime firstMonth, DateTime lastMonth)
    {
        var first = firstMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var last = lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return first == last ? $"Mileage {first}.csv" : $"Mileage {first} to {last}.csv";
    }

    /// <summary>The travel of the months from <paramref name="firstMonth"/> to the end of <paramref name="lastMonth"/>.</summary>
    public static List<VisitTravelEntry> Read(DateTime firstMonth, DateTime lastMonth) =>
        VisitTravel.Between(new DateTime(firstMonth.Year, firstMonth.Month, 1), new DateTime(lastMonth.Year, lastMonth.Month, 1).AddMonths(1).AddDays(-1));

    private static string Number(double? value) => value?.ToString("0.#", CultureInfo.InvariantCulture) ?? string.Empty;
    private static string Whole(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
}
