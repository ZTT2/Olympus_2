using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// The billing export's CSV file (same quoting as <see cref="CsvWriter"/>): one row per test session, then, after a blank line,
/// a summary of test sessions per month, site and modality.
/// </summary>
public static class BillingCsv
{
    public static readonly string[] Headers =
        { "Site", "Unit", "Modality", "Test type", "Suite or protocol", "Test date", "Signed date", "Physicist", "Retest" };

    public static readonly string[] SummaryHeaders = { "Month", "Site", "Modality", "Test sessions" };

    public const string SummaryTitle = "Summary: test sessions per month, site and modality";

    public static string Build(IReadOnlyCollection<BillingRow> rows)
    {
        var builder = new StringBuilder(CsvWriter.Build(Headers, rows.Select(r => new string?[]
        {
            r.Site, r.Unit, r.Modality, r.TestType, r.Suite, Day(r.TestDate), r.SignedDate is { } s ? Day(s) : null, r.Physicist,
            r.IsRetest ? "Yes" : "No"
        })));
        builder.AppendLine();
        builder.AppendLine(CsvWriter.Field(SummaryTitle));
        builder.Append(CsvWriter.Build(SummaryHeaders, Summary(rows).Select(s => new string?[]
        {
            s.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), s.Site, s.Modality, s.Count.ToString(CultureInfo.InvariantCulture)
        })));
        return builder.ToString();
    }

    /// <summary>Test sessions per month, site and modality: month order, then site and modality by name.</summary>
    public static List<(DateTime Month, string Site, string Modality, int Count)> Summary(IEnumerable<BillingRow> rows) =>
        rows.GroupBy(r => (r.Month, r.Site, r.Modality))
            .Select(g => (g.Key.Month, g.Key.Site, g.Key.Modality, Count: g.Count()))
            .OrderBy(s => s.Month)
            .ThenBy(s => s.Site, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.Modality, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>"Billing 2026-01 to 2026-03.csv" (one month: "Billing 2026-03.csv"; a site group's: "Billing 2026-03 East Region.csv").</summary>
    public static string FileName(DateTime firstMonth, DateTime lastMonth, string? group = null)
    {
        var first = firstMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var last = lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return (first == last ? $"Billing {first}" : $"Billing {first} to {last}") + (group is null ? "" : " " + Data.GlobalConfig.SafeFileName(group, "Site group")) + ".csv";
    }

    /// <summary>The file's bytes: UTF-8 with a byte-order mark, as the other CSV exports (Excel then reads accented names).</summary>
    public static byte[] Bytes(string csv) => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();

    private static string Day(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
