using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Records;

/// <summary>
/// A record a retention rule may cover: its kind, ID, sync Uid, site and units, and the day its retention time counts from. <see cref="TestUid"/>:
/// for an image series, the Uid of the unsigned test it belongs to (a hold on the test covers it).
/// </summary>
internal sealed record RetentionSourceRow(string RecordType, int Id, string? Uid, int? SiteId, string? SiteName, string? State, IReadOnlyList<int> UnitIds,
    DateTime Date, string Label, string? TestUid = null);

/// <summary>
/// Where each kind of record of the retention schedule (B3.28) is read: its table, its date and its site. Records that their own delete
/// always refuses are left out here (a signed test, an image series of a signed test, an imported past result), and so are image series
/// that are a unit's baseline or the evidence of a QC record or of a follow-up of a signed test; a client already archived or merged into
/// another is too, and so is one with a recent test, dose report or service call. A record with no date is never proposed. Each query
/// leaves out in SQL what is younger than its kind's cutoff (the shortest rule of the kind).
/// </summary>
internal static class RetentionSources
{
    private const string UnitSite = "LEFT JOIN Units u ON u.ID = {0} LEFT JOIN Sites s ON s.ID = CAST(u.SiteID AS INTEGER)";

    public static IEnumerable<RetentionSourceRow> Read(SqliteConnection connection, IReadOnlyDictionary<string, DateTime> cutoffs, CancellationToken cancel = default)
    {
        var rows = new List<RetentionSourceRow>();
        if (cutoffs.TryGetValue(RetentionRecordTypes.DoseReport, out var dose) && Db.TableExists(connection, "DoseReports")) rows.AddRange(DoseReports(connection, dose));
        cancel.ThrowIfCancellationRequested();
        if (cutoffs.TryGetValue(RetentionRecordTypes.UnsignedTest, out var test) && Db.TableExists(connection, "TestSessions")) rows.AddRange(UnsignedTests(connection, test));
        cancel.ThrowIfCancellationRequested();
        if (cutoffs.TryGetValue(RetentionRecordTypes.ImageSeries, out var series) && Db.TableExists(connection, "ImageSeries")) rows.AddRange(ImageSeries(connection, series));
        cancel.ThrowIfCancellationRequested();
        if (cutoffs.TryGetValue(RetentionRecordTypes.Client, out var client)) rows.AddRange(Clients(connection, client));
        return rows;
    }

    private static string Uid(SqliteConnection connection, string table, string alias) =>
        Db.HasColumn(connection, table, "Uid") ? alias + ".Uid" : "NULL";

    private static string Cutoff(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static IEnumerable<RetentionSourceRow> DoseReports(SqliteConnection connection, DateTime cutoff)
    {
        var rows = Db.Query(connection, $"""
                                         SELECT d.ID, {Uid(connection, "DoseReports", "d")}, d.SiteID, s.SiteName, s.State, d.ExamDate, d.ExamType
                                         FROM DoseReports d LEFT JOIN Sites s ON s.ID = d.SiteID
                                         WHERE d.ExamDate < $cutoff
                                         """,
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Site: r.Int(2), Name: r.Str(3), State: r.Str(4), Date: r.Date(5), Type: r.Str(6)), ("$cutoff", Cutoff(cutoff)))
            .Where(x => x.Date is not null).ToList();
        if (rows.Count == 0) return [];
        var units = Db.TableExists(connection, "DoseReportUnits")
            ? Db.Query(connection, "SELECT ReportID, UnitID FROM DoseReportUnits", r => (Report: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0)).ToLookup(x => x.Report, x => x.Unit)
            : Enumerable.Empty<(int Report, int Unit)>().ToLookup(x => x.Report, x => x.Unit);
        return rows.Select(x => new RetentionSourceRow(RetentionRecordTypes.DoseReport, x.Id, x.Uid, x.Site, x.Name, x.State, units[x.Id].ToList(), x.Date!.Value,
            $"Dose report, {x.Type ?? "exam"}, {Day(x.Date.Value)}{At(x.Name)}"));
    }

    private static IEnumerable<RetentionSourceRow> UnsignedTests(SqliteConnection connection, DateTime cutoff)
    {
        var imported = Db.HasColumn(connection, "TestSessions", "ImportID") ? " AND t.ImportID IS NULL" : "";
        return Db.Query(connection, $"""
                                     SELECT t.ID, {Uid(connection, "TestSessions", "t")}, s.ID, s.SiteName, s.State, t.UnitID, t.TestDate, t.TestType, u.Make, u.Model
                                     FROM TestSessions t {string.Format(CultureInfo.InvariantCulture, UnitSite, "t.UnitID")}
                                     WHERE (t.SignedDate IS NULL OR t.SignedDate = ''){imported} AND t.TestDate < $cutoff
                                     """,
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Site: r.Int(2), Name: r.Str(3), State: r.Str(4), Unit: r.Int(5), Date: r.Date(6), Type: r.Str(7),
                    Unit2: $"{r.Str(8)} {r.Str(9)}".Trim()), ("$cutoff", Cutoff(cutoff)))
            .Where(x => x.Date is not null)
            .Select(x => new RetentionSourceRow(RetentionRecordTypes.UnsignedTest, x.Id, x.Uid, x.Site, x.Name, x.State, x.Unit is { } u ? [u] : [],
                x.Date!.Value, $"Unsigned test, {x.Type ?? "test"}, {Day(x.Date.Value)}{(x.Unit2.Length > 0 ? ", " + x.Unit2 : "")}{At(x.Name)}"));
    }

    private static IEnumerable<RetentionSourceRow> ImageSeries(SqliteConnection connection, DateTime cutoff)
    {
        var signed = "EXISTS (SELECT 1 FROM TestSessions t WHERE t.ID = {0} AND t.SignedDate IS NOT NULL AND t.SignedDate <> '')";
        var baseline = Db.HasColumn(connection, "ImageSeries", "IsBaseline") ? " AND COALESCE(i.IsBaseline, 0) = 0" : "";
        var qc = Db.HasColumn(connection, "ImageSeries", "QcRecordID") ? " AND i.QcRecordID IS NULL" : "";
        var followUp = Db.HasColumn(connection, "ImageSeries", "TestIssueID") && Db.TableExists(connection, "TestIssues")
            ? " AND NOT EXISTS (SELECT 1 FROM TestIssues f WHERE f.ID = i.TestIssueID AND " + string.Format(CultureInfo.InvariantCulture, signed, "f.SessionID") + ")"
            : "";
        return Db.Query(connection, $"""
                                     SELECT i.ID, {Uid(connection, "ImageSeries", "i")}, s.ID, s.SiteName, s.State, i.UnitID, COALESCE(i.AcquisitionDate, i.CreatedAt),
                                            i.Modality, i.ImageCount, (SELECT {Uid(connection, "TestSessions", "ts")} FROM TestSessions ts WHERE ts.ID = i.TestSessionID)
                                     FROM ImageSeries i {string.Format(CultureInfo.InvariantCulture, UnitSite, "i.UnitID")}
                                     WHERE COALESCE(i.AcquisitionDate, i.CreatedAt) < $cutoff{baseline}{qc}{followUp}
                                       AND (i.TestSessionID IS NULL OR NOT {string.Format(CultureInfo.InvariantCulture, signed, "i.TestSessionID")})
                                     """,
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Site: r.Int(2), Name: r.Str(3), State: r.Str(4), Unit: r.Int(5), Date: r.Date(6), Modality: r.Str(7),
                    Count: r.Int(8) ?? 0, Test: r.Str(9)), ("$cutoff", Cutoff(cutoff)))
            .Where(x => x.Date is not null)
            .Select(x => new RetentionSourceRow(RetentionRecordTypes.ImageSeries, x.Id, x.Uid, x.Site, x.Name, x.State, x.Unit is { } u ? [u] : [], x.Date!.Value,
                $"Image series, {x.Modality ?? "images"}, {x.Count.Plural("image")}, {Day(x.Date.Value)}{At(x.Name)}", x.Test));
    }

    /// <summary>
    /// Clients whose last activity (a test, a dose report, a service call opened or closed) is older than the cutoff. Each kind of activity is
    /// read once, grouped by site, rather than once per site.
    /// </summary>
    private static IEnumerable<RetentionSourceRow> Clients(SqliteConnection connection, DateTime cutoff)
    {
        var archived = Db.HasColumn(connection, "Sites", "ArchivedDate") ? " AND s.ArchivedDate IS NULL" : "";
        var merged = Db.HasColumn(connection, "Sites", "MergedIntoID") ? " AND s.MergedIntoID IS NULL" : "";
        var last = new Dictionary<int, DateTime>();

        void Take(string sql)
        {
            foreach (var (site, day) in Db.Query(connection, sql, r => (Site: r.Int(0), Day: r.Date(1))))
                if (site is { } id && day is { } d && (!last.TryGetValue(id, out var seen) || d > seen)) last[id] = d;
        }

        if (Db.TableExists(connection, "TestSessions"))
            Take("SELECT CAST(u.SiteID AS INTEGER), MAX(t.TestDate) FROM TestSessions t JOIN Units u ON u.ID = t.UnitID GROUP BY CAST(u.SiteID AS INTEGER)");
        if (Db.TableExists(connection, "DoseReports")) Take("SELECT SiteID, MAX(ExamDate) FROM DoseReports GROUP BY SiteID");
        if (Db.TableExists(connection, "ServiceCalls"))
            Take("SELECT CAST(u.SiteID AS INTEGER), MAX(MAX(c.OpenedDate, COALESCE(c.ClosedDate, ''))) FROM ServiceCalls c JOIN Units u ON u.ID = c.UnitID GROUP BY CAST(u.SiteID AS INTEGER)");
        var due = last.Where(x => x.Value < cutoff).ToDictionary(x => x.Key, x => x.Value);
        if (due.Count == 0) return [];
        var units = Db.Query(connection, "SELECT ID, CAST(SiteID AS INTEGER) FROM Units", r => (Unit: r.Int(0) ?? 0, Site: r.Int(1) ?? 0)).ToLookup(x => x.Site, x => x.Unit);
        return Db.Query(connection, $"SELECT s.ID, {Uid(connection, "Sites", "s")}, s.SiteName, s.State FROM Sites s WHERE 1 = 1{archived}{merged}",
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Name: r.Str(2), State: r.Str(3)))
            .Where(x => due.ContainsKey(x.Id))
            .Select(x => new RetentionSourceRow(RetentionRecordTypes.Client, x.Id, x.Uid, x.Id, x.Name, x.State, units[x.Id].ToList(), due[x.Id],
                $"Client {x.Name ?? "site"}, last test, dose report or service work {Day(due[x.Id])}"));
    }

    private static string Day(DateTime day) => day.ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    private static string At(string? site) => site is null ? "" : $", {site}";
}
