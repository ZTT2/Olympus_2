using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>The practice's licence limit for one nuclide: the most activity it may hold (TEQ.13).</summary>
public sealed record SourceLicenceLimit(int? Id, string Nuclide, double MaxActivity, string ActivityUnit)
{
    public double? MaxMBq => ActivityUnits.ToMegaBecquerel(MaxActivity, ActivityUnit);
}

/// <summary>
/// Licence limits per nuclide (table <c>SourceLicenceLimits</c>, staff only, one row per nuclide): Source Inventory compares the
/// decay-corrected total of the check sources with them.
/// </summary>
public static class SourceLicenceLimits
{
    private const string Entity = "SourceLicenceLimit";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SourceLicenceLimits (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Nuclide  TEXT NOT NULL,
                                   MaxActivity  REAL NOT NULL,
                                   ActivityUnit  TEXT NOT NULL,
                                   CreatedDate  TEXT);
                               """);
    }

    public static List<SourceLicenceLimit> GetAll() =>
        Db.Query("SELECT ID, Nuclide, MaxActivity, ActivityUnit FROM SourceLicenceLimits ORDER BY Nuclide COLLATE NOCASE",
            r => new SourceLicenceLimit(r.Int(0), r.Str(1) ?? string.Empty, r.Real(2) ?? 0, r.Str(3) ?? ActivityUnits.MicroCurie));

    /// <summary>Sets the limit of a nuclide (replacing its earlier one), or removes it when <paramref name="maxActivity"/> is null. Audited.</summary>
    public static void Set(string nuclide, double? maxActivity, string? unit)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(nuclide)) throw new ArgumentException("Choose the nuclide.");
        if (maxActivity is { } m && m <= 0) throw new ArgumentException("The licence limit must be greater than zero.");
        if (maxActivity is not null && (unit is null || !ActivityUnits.All.Contains(unit))) throw new ArgumentException("Choose the limit's unit.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT MaxActivity || ' ' || ActivityUnit FROM SourceLicenceLimits WHERE Nuclide = $n", r => r.Str(0),
            ("$n", nuclide.Trim())).FirstOrDefault();
        // One row per nuclide (the sync natural key): a change updates it in place, so its Uid stays and two devices meet as a conflict.
        string? after = null;
        if (maxActivity is not { } max)
            Db.Execute(transaction, "DELETE FROM SourceLicenceLimits WHERE Nuclide = $n", ("$n", nuclide.Trim()));
        else
        {
            if (before is null)
                Db.Insert(transaction, "INSERT INTO SourceLicenceLimits (Nuclide, MaxActivity, ActivityUnit, CreatedDate) VALUES ($n, $m, $u, $c)",
                    ("$n", nuclide.Trim()), ("$m", max), ("$u", unit), ("$c", DateTime.UtcNow));
            else
                Db.Execute(transaction, "UPDATE SourceLicenceLimits SET MaxActivity = $m, ActivityUnit = $u WHERE Nuclide = $n",
                    ("$n", nuclide.Trim()), ("$m", max), ("$u", unit));
            after = $"{max.ToString(CultureInfo.InvariantCulture)} {unit}";
        }

        if (before != after) AuditTrail.Record(transaction, Entity, nuclide.Trim(), before is null ? AuditTrail.Created : AuditTrail.Changed, $"MaxActivity ({nuclide.Trim()})", before, after); // the nuclide is in the field: other devices rebuild no EntityID for it
        transaction.Commit();
    }
}

/// <summary>One nuclide of Source Inventory: the decay-corrected total of its check sources against the licence limit.</summary>
public sealed record NuclideInventoryRow(string Nuclide, int Sources, double TotalMBq, double? LimitMBq, string DisplayUnit)
{
    public double? PercentOfLimit => LimitMBq is > 0 and var l ? TotalMBq / l * 100 : null;
    public bool IsOverLimit => PercentOfLimit is > 100;

    /// <summary>"3 sources · 12.4 µCi of 50 µCi (25 %)", or without a limit "… · no licence limit recorded".</summary>
    public string Text
    {
        get
        {
            var total = SourceInventory.FromMegaBecquerel(TotalMBq, DisplayUnit);
            var head = $"{Sources.Plural("source")} · {TestInstrument.FormatActivity(total, DisplayUnit)}";
            if (LimitMBq is not { } limit) return head + " · no licence limit recorded";
            return $"{head} of {TestInstrument.FormatActivity(SourceInventory.FromMegaBecquerel(limit, DisplayUnit), DisplayUnit)} " +
                   $"({PercentOfLimit!.Value.ToString("0", CultureInfo.CurrentCulture)} %)";
        }
    }

    /// <summary>Above 80 % of the limit (a warning before it is reached).</summary>
    public bool IsNearLimit => PercentOfLimit is > 80 and <= 100;
}

/// <summary>One check source of Source Inventory: its activity today and the day it decays below its exempt activity.</summary>
public sealed record SourceDisposalRow(TestInstrument Source, double? ActivityToday, DateTime? ExemptDate, DateTime Today)
{
    public string Name => Source.Label;

    /// <summary>"Cs-137 · 9.62 µCi today".</summary>
    public string Detail => Source.InventoryDetail;

    /// <summary>"Exempt from 2041-03-02", "Exempt now", or what is missing.</summary>
    public string ExemptText => Source.ExemptActivity is null
        ? "No exempt activity recorded"
        : ExemptDate is not { } date
            ? "No decay date: the activity, reference date or half-life is missing"
            : date.Date <= Today.Date ? "Below exempt activity: may be disposed of" : $"Exempt from {date.ToIsoDay()}";
}

/// <summary>
/// Source Inventory (TEQ.13): totals per nuclide of the check sources in use against the licence limits, and the day each source
/// decays below its exempt activity. Pure.
/// </summary>
public static class SourceInventory
{
    public static double FromMegaBecquerel(double mbq, string unit) =>
        ActivityUnits.ToMegaBecquerel(1, unit) is > 0 and var perUnit ? mbq / perUnit : mbq;

    /// <summary>Totals per nuclide on <paramref name="day"/> (sources without a nuclide or activity are left out), in name order.</summary>
    public static List<NuclideInventoryRow> Totals(IEnumerable<TestInstrument> sources, IEnumerable<SourceLicenceLimit> limits, DateTime day)
    {
        var limitList = limits.ToList();
        return sources.Where(s => s.IsCheckSource && !s.IsRetired && !string.IsNullOrWhiteSpace(s.Nuclide))
            .GroupBy(s => s.Nuclide!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var withActivity = g.Select(s => s.ActivityMBqOn(day)).OfType<double>().ToList();
                var limit = limitList.FirstOrDefault(l => string.Equals(l.Nuclide, g.Key, StringComparison.OrdinalIgnoreCase));
                var unit = limit?.ActivityUnit ?? g.Select(s => s.ActivityUnit).FirstOrDefault(u => u is not null) ?? ActivityUnits.MicroCurie;
                return new NuclideInventoryRow(g.Key, g.Count(), withActivity.Sum(), limit?.MaxMBq, unit);
            })
            .OrderBy(r => r.Nuclide, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The first day the source's decay-corrected activity is at or below its exempt activity: reference date + half-life ×
    /// log2(activity / exempt). The reference date itself when it already is; null without an activity, reference date,
    /// exempt activity or a known half-life.
    /// </summary>
    public static DateTime? ExemptDate(TestInstrument source)
    {
        if (source.Activity is not { } a || source.ExemptActivity is not { } exempt || exempt <= 0) return null;
        if (source.ActivityReferenceDate is not { } reference) return null;
        if (a <= exempt) return reference.Date;
        if (RadionuclideDataService.Get(source.Nuclide) is not { } n || n.HalfLifeHours <= 0) return null;
        var hours = n.HalfLifeHours * Math.Log2(a / exempt);
        if (double.IsNaN(hours) || hours > TimeSpan.MaxValue.TotalHours / 2) return null;
        var moment = (source.ActivityReferenceMoment ?? reference).AddHours(hours);
        return moment.Date < DateTime.MaxValue.Date ? moment.Date.AddDays(moment.TimeOfDay > TimeSpan.Zero ? 1 : 0) : null;
    }

    /// <summary>The disposal rows of the check sources in use, the soonest exempt first.</summary>
    public static List<SourceDisposalRow> Disposal(IEnumerable<TestInstrument> sources, DateTime today) =>
        sources.Where(s => s.IsCheckSource && !s.IsRetired)
            .Select(s => new SourceDisposalRow(s, s.ActivityOn(today), ExemptDate(s), today.Date))
            .OrderBy(r => r.ExemptDate ?? DateTime.MaxValue).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
