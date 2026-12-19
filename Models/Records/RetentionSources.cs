using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Records;

/// <summary>A record a retention rule may cover: its kind, ID, sync Uid, site and units, and the day its retention time counts from.</summary>
internal sealed record RetentionSourceRow(string RecordType, int Id, string? Uid, int? SiteId, string? SiteName, string? State, IReadOnlyList<int> UnitIds,
    DateTime Date, string Label);

/// <summary>
/// Where each kind of record of the retention schedule (B3.28) is read: its table, its date and its site. Records that their own delete
/// always refuses are left out here (a signed test, an image series of a signed test, an imported past result); a client already archived
/// or merged into another is too. A record with no date is never proposed.
/// </summary>
internal static class RetentionSources
{
    private const string UnitSite = "LEFT JOIN Units u ON u.ID = {0} LEFT JOIN Sites s ON s.ID = CAST(u.SiteID AS INTEGER)";

    public static IEnumerable<RetentionSourceRow> Read(SqliteConnection connection, IReadOnlySet<string> types)
    {
        var rows = new List<RetentionSourceRow>();
        if (types.Contains(RetentionRecordTypes.DoseReport) && Db.TableExists(connection, "DoseReports")) rows.AddRange(DoseReports(connection));
        if (types.Contains(RetentionRecordTypes.UnsignedTest) && Db.TableExists(connection, "TestSessions")) rows.AddRange(UnsignedTests(connection));
        if (types.Contains(RetentionRecordTypes.ImageSeries) && Db.TableExists(connection, "ImageSeries")) rows.AddRange(ImageSeries(connection));
        if (types.Contains(RetentionRecordTypes.Client)) rows.AddRange(Clients(connection));
        return rows;
    }

    private static string Uid(SqliteConnection connection, string table, string alias) =>
        Db.HasColumn(connection, table, "Uid") ? alias + ".Uid" : "NULL";

    private static IEnumerable<RetentionSourceRow> DoseReports(SqliteConnection connection)
    {
        var units = Db.TableExists(connection, "DoseReportUnits")
            ? Db.Query(connection, "SELECT ReportID, UnitID FROM DoseReportUnits", r => (Report: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0)).ToLookup(x => x.Report, x => x.Unit)
            : Enumerable.Empty<(int Report, int Unit)>().ToLookup(x => x.Report, x => x.Unit);
        return Db.Query(connection, $"""
                                     SELECT d.ID, {Uid(connection, "DoseReports", "d")}, d.SiteID, s.SiteName, s.State, d.ExamDate, d.ExamType
                                     FROM DoseReports d LEFT JOIN Sites s ON s.ID = d.SiteID
                                     """,
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Site: r.Int(2), Name: r.Str(3), State: r.Str(4), Date: r.Date(5), Type: r.Str(6)))
            .Where(x => x.Date is not null)
            .Select(x => new RetentionSourceRow(RetentionRecordTypes.DoseReport, x.Id, x.Uid, x.Site, x.Name, x.State, units[x.Id].ToList(), x.Date!.Value,
                $"Dose report, {x.Type ?? "exam"}, {Day(x.Date.Value)}{At(x.Name)}"));
    }

    private static IEnumerable<RetentionSourceRow> UnsignedTests(SqliteConnection connection)
    {
        var imported = Db.HasColumn(connection, "TestSessions", "ImportID") ? " AND t.ImportID IS NULL" : "";
        return Db.Query(connection, $"""
                                     SELECT t.ID, {Uid(connection, "TestSessions", "t")}, s.ID, s.SiteName, s.State, t.UnitID, t.TestDate, t.TestType, u.Make, u.Model
                                     FROM TestSessions t {string.Format(CultureInfo.InvariantCulture, UnitSite, "t.UnitID")}
                                     WHERE (t.SignedDate IS NULL OR t.SignedDate = ''){imported}
                                     """,
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Site: r.Int(2), Name: r.Str(3), State: r.Str(4), Unit: r.Int(5), Date: r.Date(6), Type: r.Str(7),
                    Unit2: $"{r.Str(8)} {r.Str(9)}".Trim()))
            .Where(x => x.Date is not null)
            .Select(x => new RetentionSourceRow(RetentionRecordTypes.UnsignedTest, x.Id, x.Uid, x.Site, x.Name, x.State, x.Unit is { } u ? [u] : [],
                x.Date!.Value, $"Unsigned test, {x.Type ?? "test"}, {Day(x.Date.Value)}{(x.Unit2.Length > 0 ? ", " + x.Unit2 : "")}{At(x.Name)}"));
    }

    private static IEnumerable<RetentionSourceRow> ImageSeries(SqliteConnection connection) =>
        Db.Query(connection, $"""
                              SELECT i.ID, {Uid(connection, "ImageSeries", "i")}, s.ID, s.SiteName, s.State, i.UnitID, COALESCE(i.AcquisitionDate, i.CreatedAt),
                                     i.Modality, i.ImageCount
                              FROM ImageSeries i {string.Format(CultureInfo.InvariantCulture, UnitSite, "i.UnitID")}
                              WHERE i.TestSessionID IS NULL
                                 OR NOT EXISTS (SELECT 1 FROM TestSessions t WHERE t.ID = i.TestSessionID AND t.SignedDate IS NOT NULL AND t.SignedDate <> '')
                              """,
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Site: r.Int(2), Name: r.Str(3), State: r.Str(4), Unit: r.Int(5), Date: r.Date(6), Modality: r.Str(7),
                    Count: r.Int(8) ?? 0))
            .Where(x => x.Date is not null)
            .Select(x => new RetentionSourceRow(RetentionRecordTypes.ImageSeries, x.Id, x.Uid, x.Site, x.Name, x.State, x.Unit is { } u ? [u] : [], x.Date!.Value,
                $"Image series, {x.Modality ?? "images"}, {x.Count.Plural("image")}, {Day(x.Date.Value)}{At(x.Name)}"));

    private static IEnumerable<RetentionSourceRow> Clients(SqliteConnection connection)
    {
        var archived = Db.HasColumn(connection, "Sites", "ArchivedDate") ? " AND s.ArchivedDate IS NULL" : "";
        var merged = Db.HasColumn(connection, "Sites", "MergedIntoID") ? " AND s.MergedIntoID IS NULL" : "";
        var tests = Db.TableExists(connection, "TestSessions");
        var units = Db.Query(connection, "SELECT ID, CAST(SiteID AS INTEGER) FROM Units", r => (Unit: r.Int(0) ?? 0, Site: r.Int(1) ?? 0)).ToLookup(x => x.Site, x => x.Unit);
        return Db.Query(connection, $"""
                                     SELECT s.ID, {Uid(connection, "Sites", "s")}, s.SiteName, s.State,
                                            {(tests ? "(SELECT MAX(t.TestDate) FROM TestSessions t JOIN Units u ON u.ID = t.UnitID WHERE CAST(u.SiteID AS INTEGER) = s.ID)" : "NULL")}
                                     FROM Sites s WHERE 1 = 1{archived}{merged}
                                     """,
                r => (Id: r.Int(0) ?? 0, Uid: r.Str(1), Name: r.Str(2), State: r.Str(3), Date: r.Date(4)))
            .Where(x => x.Date is not null)
            .Select(x => new RetentionSourceRow(RetentionRecordTypes.Client, x.Id, x.Uid, x.Id, x.Name, x.State, units[x.Id].ToList(), x.Date!.Value,
                $"Client {x.Name ?? "site"}, last test {Day(x.Date.Value)}"));
    }

    private static string Day(DateTime day) => day.ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    private static string At(string? site) => site is null ? "" : $", {site}";
}
