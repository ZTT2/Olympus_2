using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One result of a signed test session as the fleet export reads it. <see cref="UnitId"/> is the database id, used only to number
/// the units of one export (<see cref="FleetExport.Anonymise"/>); it is never written.
/// </summary>
public sealed record FleetResult(int UnitId, string Modality, string Manufacturer, string Model, string? SoftwareVersion, int? InstallYear,
    string TestId, string TestName, string? Inputs, double? Value, int Decimals, string? UnitOfMeasure, string Status, DateTime Month);

/// <summary>A <see cref="FleetResult"/> as written: the unit is a code that means something only inside one file ("U007").</summary>
public sealed record FleetExportRow(string UnitCode, FleetResult Result);

/// <summary>One model's results of one test, aggregated across units (the export's Aggregate by model).</summary>
public sealed record FleetAggregateRow(string Modality, string Manufacturer, string Model, string TestId, string TestName, string? UnitOfMeasure,
    int Decimals, int Units, int Results, double? Mean, double? StandardDeviation, double? Min, double? Max, double? PassRate);

/// <summary>The aggregated export: the rows kept, and how many model and test groups were left out for having too few units.</summary>
public sealed record FleetAggregate(IReadOnlyList<FleetAggregateRow> Rows, int SuppressedGroups);

/// <summary>
/// Fleet export (glossary): the results of signed test sessions by make and model, anonymised for research or benchmarking. Nothing
/// that names a site, a unit, a room or a person leaves: no site, address, serial number, room, physicist, session id or day; the
/// month only; units are numbered at random for each export. Read only; nothing is stored.
/// </summary>
public static class FleetExport
{
    /// <summary>An aggregated group (a model and a test) needs results from this many units, else it is left out.</summary>
    public const int MinimumUnits = 3;

    /// <summary>
    /// The judged and Recorded results of the signed, Complete test sessions tested from the first day of
    /// <paramref name="firstMonth"/> to the last day of <paramref name="lastMonth"/>, of units in the modality group
    /// <paramref name="modalityGroup"/> (null: every group). A for-each result counts under its suite test id. Rows the session's
    /// rules leave out are not read.
    /// </summary>
    public static List<FleetResult> Read(string? modalityGroup, DateTime firstMonth, DateTime lastMonth)
    {
        var from = new DateTime(firstMonth.Year, firstMonth.Month, 1);
        var to = new DateTime(lastMonth.Year, lastMonth.Month, 1).AddMonths(1);
        if (to <= from) return new List<FleetResult>();

        using var connection = Db.Open();
        if (!Db.TableExists(connection, "TestSessions")) return new List<FleetResult>();
        var rows = Db.Query(connection, $"""
                                         SELECT u.ID, COALESCE(u.Modality, s.UnitType), u.Make, u.Model, u.SoftwareVersion, u.InstallDate,
                                                r.TestID, r.TestName, r.InputData, r.ResultValue, r.Decimals, r.ResultUnit, r.Status, s.TestDate
                                         FROM TestResults r
                                         JOIN TestSessions s ON s.ID = r.SessionID
                                         JOIN Units u ON u.ID = s.UnitID
                                         WHERE s.Status = $complete AND s.SignedDate IS NOT NULL
                                           AND s.TestDate >= $from AND s.TestDate < $to
                                           AND r.Status IN ($pass, $fail, $recorded) AND {TestManager.NotLeftOutByRules}
                                         ORDER BY s.TestDate, s.ID, r.SortOrder
                                         """,
            r =>
            {
                var modality = r.Str(1) ?? string.Empty;
                var date = r.Date(13) ?? from;
                return new FleetResult(r.Int(0) ?? 0, ModalityGroup.ForModality(modality)?.Name ?? modality,
                    r.Str(2)?.Trim() ?? string.Empty, r.Str(3)?.Trim() ?? string.Empty, r.Str(4).NullIfBlank(), r.Date(5)?.Year,
                    ForEachKinds.BaseId(r.Str(6) ?? string.Empty), r.Str(7) ?? string.Empty, NumericInputs(r.Str(8)), r.Real(9),
                    r.Int(10) ?? 2, r.Str(11).NullIfBlank(), r.Str(12) ?? string.Empty, new DateTime(date.Year, date.Month, 1));
            },
            ("$complete", TestSession.Complete), ("$from", Day(from)), ("$to", Day(to)),
            ("$pass", TestStatus.Pass), ("$fail", TestStatus.Fail), ("$recorded", TestStatus.Recorded));
        return modalityGroup is null
            ? rows
            : rows.Where(r => string.Equals(r.Modality, modalityGroup, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// The numbers typed for a result, "key=value; key=value" by key. Text inputs (which could name a room or a person) and the
    /// app's own marks (keys starting with ":") are left out; null when nothing is left.
    /// </summary>
    public static string? NumericInputs(string? inputData)
    {
        var parts = TestResult.InputsFromJson(inputData)
            .Where(p => !p.Key.StartsWith(':') && double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value!.Trim()}")
            .ToList();
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>
    /// Numbers the units at random ("U001" …; the order of the numbers says nothing about the database) and sorts the rows by
    /// modality, manufacturer, model, unit code, month and test id, so the file's order says nothing either.
    /// </summary>
    public static List<FleetExportRow> Anonymise(IReadOnlyCollection<FleetResult> results, Random random)
    {
        var units = results.Select(r => r.UnitId).Distinct().ToArray();
        random.Shuffle(units);
        var width = Math.Max(3, units.Length.ToString(CultureInfo.InvariantCulture).Length);
        var codes = units.Select((id, i) => (id, code: "U" + (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0')))
            .ToDictionary(p => p.id, p => p.code);
        return results.Select(r => new FleetExportRow(codes[r.UnitId], r))
            .OrderBy(r => r.Result.Modality, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Result.Manufacturer, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Result.Model, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.UnitCode, StringComparer.Ordinal)
            .ThenBy(r => r.Result.Month)
            .ThenBy(r => r.Result.TestId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Per model (modality, manufacturer and model, ignoring case and spacing) and test: units, results, mean, standard deviation,
    /// minimum, maximum and pass rate (<see cref="TestStatistics.Summarize(IEnumerable{ResultPoint}, Func{string, IReadOnlyList{string}}?)"/>:
    /// Recorded results count in the values, not the pass rate). A group with results from fewer than <see cref="MinimumUnits"/>
    /// units is left out and counted.
    /// </summary>
    public static FleetAggregate Aggregate(IEnumerable<FleetResult> results)
    {
        var rows = new List<FleetAggregateRow>();
        var suppressed = 0;
        foreach (var model in results.GroupBy(r => (r.Modality.Norm(), r.Manufacturer.Norm(), r.Model.Norm()))
                     .OrderBy(g => g.Key.Item1, StringComparer.Ordinal).ThenBy(g => g.Key.Item2, StringComparer.Ordinal)
                     .ThenBy(g => g.Key.Item3, StringComparer.Ordinal))
        {
            var first = model.First();
            var points = model.Select(r => new ResultPoint(r.UnitId, 0, r.Month, r.TestId, r.TestName, null, null, r.Value,
                r.UnitOfMeasure, r.Decimals, r.Status, null, null)).ToList();
            foreach (var test in TestStatistics.Summarize(points))
            {
                if (test.Units < MinimumUnits)
                {
                    suppressed++;
                    continue;
                }

                rows.Add(new FleetAggregateRow(first.Modality, first.Manufacturer, first.Model, test.TestId, test.TestName, test.Unit,
                    test.Decimals, test.Units, test.Results, test.Mean, test.StandardDeviation, test.Min, test.Max, test.PassRate));
            }
        }

        return new FleetAggregate(rows, suppressed);
    }

    private static string Day(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
