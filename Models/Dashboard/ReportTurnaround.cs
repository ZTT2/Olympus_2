using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Dashboard;

/// <summary>A completed test whose report is not signed yet (DSH.05): its unit, site, test date and the days since the visit.</summary>
public sealed record WaitingReport(int SessionId, int UnitId, int? SiteId, string UnitLabel, string? SiteName, DateTime TestDate, int DaysWaiting)
{
    /// <summary>"Cedar Ridge · MR 1 · 14 d since the visit".</summary>
    public string Text => $"{(string.IsNullOrWhiteSpace(SiteName) ? "No site" : SiteName)} · {UnitLabel} · {DaysWaiting} d since the visit";

    /// <summary>"12 d since the visit".</summary>
    public string DaysText => $"{DaysWaiting} d since the visit";
}

/// <summary>
/// The Report turnaround tile (DSH.05): the median whole days from the test date to the signed report over the last
/// <see cref="ReportTurnaround.WindowDays"/> days, against the account's target, and the reports still waiting to be signed, slowest first.
/// </summary>
public sealed record TurnaroundSummary(int? MedianDays, int SignedCount, int TargetDays, IReadOnlyList<WaitingReport> Waiting)
{
    /// <summary>Reports waiting longer than the target.</summary>
    public int WaitingOverTarget => Waiting.Count(w => w.DaysWaiting > TargetDays);

    /// <summary>Ok at or below the target, Warn up to half as much again, Bad beyond; Info with no signed report to measure.</summary>
    public string Tone => MedianDays switch
    {
        null => "Info",
        var d when d <= TargetDays => "Ok",
        var d when d <= TargetDays * 1.5 => "Warn",
        _ => "Bad"
    };

    public string Word => MedianDays is null ? "No data" : MedianDays <= TargetDays ? "On target" : "Over target";

    /// <summary>"Target 7 d · 2 reports waiting over 7 d".</summary>
    public string Hint => $"Target {TargetDays} d · " + (WaitingOverTarget > 0
        ? $"{WaitingOverTarget.Plural("report")} waiting over {TargetDays} d"
        : Waiting.Count > 0 ? $"{Waiting.Count.Plural("report")} waiting to be signed" : "no report waiting");
}

/// <summary>Report turnaround for the Dashboard tile (DSH.05). The glossary's report turnaround, measured to signed. Reads only.</summary>
public static class ReportTurnaround
{
    public const int DefaultTargetDays = 7;

    /// <summary>The signed tests counted: signed in the last this many days.</summary>
    public const int WindowDays = 90;

    /// <summary>Unsigned completed tests older than this are left out of the waiting list (old data, not this year's work).</summary>
    public const int WaitingLimitDays = 365;

    /// <summary>The targets the Customise panel offers, in days.</summary>
    public static IReadOnlyList<int> TargetChoices { get; } = new[] { 3, 5, 7, 10, 14, 21, 30 };

    /// <summary>
    /// The summary from the signed tests (test date, signed date) and the completed tests not signed yet; the waiting list is slowest
    /// first, at most <paramref name="keep"/> rows.
    /// </summary>
    public static TurnaroundSummary Build(IEnumerable<(DateTime TestDate, DateTime SignedDate)> signed, IEnumerable<WaitingReport> waiting,
        int targetDays, DateTime today, int keep = 5)
    {
        var from = today.Date.AddDays(-WindowDays);
        var days = signed.Where(s => s.SignedDate.Date >= from)
            .Select(s => (int?)Math.Max(0, (s.SignedDate.Date - s.TestDate.Date).Days)).ToList();
        var median = DashboardCharts.RoundDays(DashboardCharts.Median(days));
        var list = waiting.Where(w => w.DaysWaiting <= WaitingLimitDays)
            .OrderByDescending(w => w.DaysWaiting).ThenBy(w => w.SessionId).Take(keep).ToList();
        return new TurnaroundSummary(median, days.Count, targetDays, list);
    }

    /// <summary>Reads the signed and the waiting tests and builds the summary (any thread); with <paramref name="sites"/> only those of these sites.</summary>
    public static TurnaroundSummary Read(int targetDays, DateTime today, IReadOnlySet<int>? sites = null)
    {
        bool Keep(int? site) => sites is null || site is { } id && sites.Contains(id);
        var from = today.Date.AddDays(-WindowDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var signed = Db.Query("SELECT s.TestDate, s.SignedDate, CAST(u.SiteID AS INTEGER) FROM TestSessions s LEFT JOIN Units u ON u.ID = s.UnitID WHERE s.Status = $c AND s.SignedDate IS NOT NULL AND s.SignedDate >= $from",
                r => (Test: r.Date(0), Signed: r.Date(1), Site: r.Int(2)), ("$c", TestSession.Complete), ("$from", from))
            .Where(r => r.Test is not null && r.Signed is not null && Keep(r.Site)).Select(r => (r.Test!.Value, r.Signed!.Value)).ToList();
        var waiting = Db.Query($"""
                               SELECT s.ID, s.UnitID, u.SiteID, u.Make, u.Model, u.Modality, si.SiteName, s.TestDate
                               FROM TestSessions s JOIN Units u ON u.ID = s.UnitID LEFT JOIN Sites si ON si.ID = CAST(u.SiteID AS INTEGER)
                               WHERE s.Status = $c AND s.SignedDate IS NULL AND {LiveRecords.Unit("u")}
                               """,
            r =>
            {
                var test = r.Date(7) ?? today;
                return new WaitingReport(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2),
                    Units.MakeModelLabel(new Units { Make = r.Str(3), Model = r.Str(4), Modality = r.Str(5) }), r.Str(6), test,
                    Math.Max(0, (today.Date - test.Date).Days));
            }, ("$c", TestSession.Complete));
        return Build(signed, waiting.Where(w => Keep(w.SiteId)), targetDays, today);
    }
}
