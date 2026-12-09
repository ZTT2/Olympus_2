using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// The fleet export's CSV files (<see cref="CsvWriter"/> quoting; bytes through <see cref="BillingCsv.Bytes"/>): one row per result,
/// or with Aggregate by model one row per model and test. No column names a site, unit, room, person, session or day.
/// </summary>
public static class FleetCsv
{
    public static readonly string[] Headers =
    {
        "Unit", "Modality", "Manufacturer", "Model", "Software version", "Install year", "Test ID", "Test name", "Inputs", "Result",
        "Unit of measure", "Pass/fail", "Test month"
    };

    public static readonly string[] AggregateHeaders =
    {
        "Modality", "Manufacturer", "Model", "Test ID", "Test name", "Unit of measure", "Units", "Results", "Mean", "SD", "Min", "Max",
        "Pass rate (%)"
    };

    public static string Build(IEnumerable<FleetExportRow> rows) => CsvWriter.Build(Headers, rows.Select(row =>
    {
        var r = row.Result;
        return new string?[]
        {
            row.UnitCode, r.Modality, r.Manufacturer, r.Model, r.SoftwareVersion, r.InstallYear?.ToString(CultureInfo.InvariantCulture),
            r.TestId, r.TestName, r.Inputs, CsvWriter.Number(r.Value, r.Decimals), r.UnitOfMeasure, r.Status,
            r.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture)
        };
    }));

    /// <summary>The aggregate rows; the mean and SD carry two more decimals than the results.</summary>
    public static string BuildAggregate(IEnumerable<FleetAggregateRow> rows) => CsvWriter.Build(AggregateHeaders, rows.Select(r => new string?[]
    {
        r.Modality, r.Manufacturer, r.Model, r.TestId, r.TestName, r.UnitOfMeasure, r.Units.ToString(CultureInfo.InvariantCulture),
        r.Results.ToString(CultureInfo.InvariantCulture), CsvWriter.Number(r.Mean, r.Decimals + 2),
        CsvWriter.Number(r.StandardDeviation, r.Decimals + 2), CsvWriter.Number(r.Min, r.Decimals), CsvWriter.Number(r.Max, r.Decimals),
        CsvWriter.Number(r.PassRate * 100, 1)
    }));

    /// <summary>"Fleet export CT 2026-01 to 2026-12.csv"; "Fleet averages …" when aggregated; "All modalities" without a modality.</summary>
    public static string FileName(string? modalityGroup, DateTime firstMonth, DateTime lastMonth, bool aggregate)
    {
        var first = firstMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var last = lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var months = first == last ? first : $"{first} to {last}";
        var kind = aggregate ? "Fleet averages" : "Fleet export";
        var modality = (modalityGroup ?? "All modalities").Replace('/', '-').Replace('\\', '-');
        return $"{kind} {modality} {months}.csv";
    }
}
