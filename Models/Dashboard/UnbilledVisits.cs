using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Dashboard;

/// <summary>The months one Billing Export covered (first and last month, both included).</summary>
public sealed record BilledRange(DateTime FirstMonth, DateTime LastMonth)
{
    public bool Covers(DateTime day)
    {
        var month = new DateTime(day.Year, day.Month, 1);
        return month >= new DateTime(FirstMonth.Year, FirstMonth.Month, 1) && month <= new DateTime(LastMonth.Year, LastMonth.Month, 1);
    }
}

/// <summary>A completed site visit (a site and a test day with completed tests), with its test time and travel.</summary>
public sealed record CompletedVisit(int SiteId, string SiteName, DateTime Day, int Tests, int TestSeconds, int TravelMinutes, double Miles);

/// <summary>The Unbilled visits tile (DSH.13): completed visits of the last months that no Billing Export saved here has covered.</summary>
public sealed record UnbilledSummary(IReadOnlyList<CompletedVisit> Visits, bool HasExportLog, DateTime From)
{
    public int Count => Visits.Count;
    public double TestHours => Math.Round(Visits.Sum(v => v.TestSeconds) / 3600.0, 1);
    public double TravelHours => Math.Round(Visits.Sum(v => v.TravelMinutes) / 60.0, 1);
    public double Miles => Math.Round(Visits.Sum(v => v.Miles), 0);

    /// <summary>"6.5 h tested · 2 h travel · 120 mi waiting", with a note when no export was ever saved here.</summary>
    public string Hint
    {
        get
        {
            if (Count == 0) return HasExportLog ? "Every completed visit is in a Billing Export" : "No completed visits since " + From.ToString("d MMM", CultureInfo.CurrentCulture);
            var parts = new List<string> { $"{Num(TestHours)} h tested" };
            if (TravelHours > 0) parts.Add($"{Num(TravelHours)} h travel");
            if (Miles > 0) parts.Add($"{Num(Miles)} mi");
            var text = string.Join(" · ", parts) + " waiting";
            return HasExportLog ? text : text + " · no Billing Export saved on this computer yet";
        }
    }

    private static string Num(double value) => value.ToString("0.#", CultureInfo.CurrentCulture);
}

/// <summary>
/// Completed visits not yet in a Billing Export (DSH.13). A visit is a site and a day with completed tests (as the visit travel log
/// keys it); it is billed when a Billing Export saved on this computer (<c>BillingExportLog</c>) covered its month, or when it is on an invoice
/// (<see cref="Money.Invoices.BilledVisits"/>, Q93). Only the last
/// <see cref="WindowMonths"/> months are counted, so old work from before the log does not swamp the tile.
/// </summary>
public static class UnbilledVisits
{
    /// <summary>Months counted: this month and the two before it.</summary>
    public const int WindowMonths = 3;

    public static DateTime FromOf(DateTime today) => new DateTime(today.Year, today.Month, 1).AddMonths(1 - WindowMonths);

    /// <summary>The visits from <see cref="FromOf"/> on whose month no range covers, oldest first.</summary>
    public static UnbilledSummary Build(IEnumerable<CompletedVisit> visits, IReadOnlyList<BilledRange> billed, DateTime today)
    {
        var from = FromOf(today);
        var open = visits.Where(v => v.Day.Date >= from && v.Day.Date <= today.Date && !billed.Any(r => r.Covers(v.Day)))
            .OrderBy(v => v.Day).ThenBy(v => v.SiteName, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new UnbilledSummary(open, billed.Count > 0, from);
    }

    /// <summary>Reads the completed tests, their time entries and the visit travel of the window (any thread); a visit on an invoice is left out.</summary>
    public static IReadOnlyList<CompletedVisit> Read(DateTime today, int months = WindowMonths)
    {
        var from = new DateTime(today.Year, today.Month, 1).AddMonths(1 - months);
        using var connection = Db.Open();
        var invoiced = Money.Invoices.BilledVisits(connection);
        var sessions = Db.Query(connection, $"""
                                            SELECT s.Uid, s.TestDate, CAST(u.SiteID AS INTEGER), si.SiteName
                                            FROM TestSessions s JOIN Units u ON u.ID = s.UnitID LEFT JOIN Sites si ON si.ID = CAST(u.SiteID AS INTEGER)
                                            WHERE s.Status = $c AND s.TestDate >= $from AND u.SiteID IS NOT NULL AND {LiveRecords.Unit("u")}
                                            """,
            r => (Uid: r.Str(0), Day: r.Date(1), Site: r.Int(2), Name: r.Str(3)),
            ("$c", TestSession.Complete), ("$from", from.ToIsoDay())).Where(s => s.Day is not null && s.Site is not null).ToList();
        var seconds = Db.TableExists(connection, "TimeEntries")
            ? Db.Query(connection, "SELECT EntityUid, SUM(Seconds) FROM TimeEntries WHERE EntityTable = 'TestSessions' GROUP BY EntityUid",
                r => (Uid: r.Str(0) ?? string.Empty, Seconds: r.Int(1) ?? 0)).ToDictionary(x => x.Uid, x => x.Seconds)
            : new Dictionary<string, int>();
        var travel = Db.TableExists(connection, "VisitTravel")
            ? VisitTravel.Between(from, today).ToDictionary(t => (t.SiteId, t.VisitDate.Date))
            : new Dictionary<(int, DateTime), VisitTravelEntry>();
        return sessions.GroupBy(s => (Site: s.Site!.Value, Day: s.Day!.Value.Date)).Where(g => !invoiced.ContainsKey(g.Key)).Select(g =>
        {
            var trip = travel.GetValueOrDefault((g.Key.Site, g.Key.Day));
            return new CompletedVisit(g.Key.Site, g.First().Name ?? string.Empty, g.Key.Day, g.Count(),
                g.Sum(s => s.Uid is { } uid ? seconds.GetValueOrDefault(uid) : 0), trip?.TravelMinutes ?? 0, trip?.Miles ?? 0);
        }).ToList();
    }
}
