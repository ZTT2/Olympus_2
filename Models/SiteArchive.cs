using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>What archiving a site keeps and what it stops, as the dialog shows it.</summary>
public sealed record ArchivePreview(int SiteId, string Name, int Units, int Tests, int SignedTests, int DueDates, int Drafts, int UnsignedTests, int OpenFollowUps, int PlannedVisits,
    int OpenRequests, int UnbilledVisits, IReadOnlyList<string> ClientAccounts);

/// <summary>An archived site as the Archived sites list shows it.</summary>
public sealed record ArchivedSite(Sites Site, int Units, int Tests, string SearchText);

/// <summary>
/// Archive a client (Q75): a state of the whole site, not a delete. Its units, tests, documents and history stay exactly as they
/// are; the site leaves the lists, counts, due dates, notices, plans and scheduled sends (<see cref="LiveRecords"/>,
/// <see cref="EquipmentManager.GetSites"/>) until it is restored. Administrators and physicists only.
/// </summary>
public static partial class SiteArchive
{
    public const string Field = "Archived";
    public const string ArchivedMessage = "This site is archived. Restore it first.";

    /// <summary>What the dialog says about the client accounts of the site.</summary>
    public const string ClientsText = "They can still open the signed reports they have. They get no due dates, visits, follow-ups, notices or messages for this site, and can't send any.";

    public static bool IsArchived(int? siteId) =>
        siteId is { } id && Db.Query("SELECT 1 FROM Sites WHERE ID = $id AND ArchivedDate IS NOT NULL", _ => true, ("$id", id)).Any();

    internal static bool IsArchived(SqliteTransaction transaction, int? siteId) =>
        siteId is { } id && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Sites WHERE ID = $id AND ArchivedDate IS NOT NULL", ("$id", id)) > 0;

    /// <summary>Refuses new work for people outside (messages, requests, answers) at an archived site.</summary>
    internal static void EnsureInUse(SqliteTransaction transaction, int? siteId)
    {
        if (IsArchived(transaction, siteId)) throw new InvalidOperationException(ArchivedMessage);
    }

    public static ArchivePreview Preview(int siteId, DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        var site = EquipmentManager.GetSite(siteId) ?? throw new InvalidOperationException("That site no longer exists.");
        var units = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId).ToList();
        var due = TestSchedule.GetSchedule(units.Where(u => !u.IsRetired && u.IsInService), [site], today).Count(d => d.State != DueState.NotScheduled);
        var followUps = TestIssues.ForSite(siteId).Count(i => i.IsOpen);
        using var connection = Db.Open();
        int Count(string table, string sql) => Db.TableExists(connection, table) ? (int)Db.ScalarLong(connection, sql, ("$s", siteId)) : 0;
        const string ofSite = "UnitID IN (SELECT ID FROM Units WHERE CAST(SiteID AS INTEGER) = $s)";
        return new ArchivePreview(siteId, site.Name ?? "Site", units.Count,
            Count("TestSessions", $"SELECT COUNT(*) FROM TestSessions WHERE {ofSite}"),
            Count("TestSessions", $"SELECT COUNT(*) FROM TestSessions WHERE {ofSite} AND SignedDate IS NOT NULL"),
            due,
            Count("TestSessions", $"SELECT COUNT(*) FROM TestSessions WHERE {ofSite} AND Status = '{TestSession.Draft}'"),
            Count("TestSessions", $"SELECT COUNT(*) FROM TestSessions WHERE {ofSite} AND Status = '{TestSession.Complete}' AND SignedDate IS NULL"),
            followUps,
            Count("CalendarTasks", $"SELECT COUNT(*) FROM CalendarTasks WHERE IsCompleted = 0 AND (SiteID = $s OR {ofSite})"),
            Count("ClientRequests", "SELECT COUNT(*) FROM ClientRequests WHERE SiteID = $s AND Status IN ('Open', 'Acknowledged')"),
            Unbilled(siteId, today),
            Db.Query(connection, "SELECT u.Username FROM ClientSites c JOIN Users u ON u.ID = c.UserID WHERE c.SiteID = $s ORDER BY u.Username COLLATE NOCASE", r => r.GetString(0), ("$s", siteId)));
    }

    private static int Unbilled(int siteId, DateTime today) =>
        Dashboard.UnbilledVisits.Build(Dashboard.UnbilledVisits.Read(today).Where(v => v.SiteId == siteId), Services.BillingExportLog.Default.Ranges(), today).Count;

    /// <summary>Archives the site, with an optional reason; the audit trail records who and when.</summary>
    /// <param name="alsoRecord">More audit rows written in the same transaction (the retention schedule's, B3.28).</param>
    public static void Archive(int siteId, string? reason, DateTime now, Action<SqliteTransaction>? alsoRecord = null)
    {
        ClientAccess.EnsureCanEdit();
        var why = reason.NullIfBlank();
        if (why?.Length > 500) throw new ArgumentException("Keep the reason under 500 characters.", nameof(reason));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = Read(transaction, siteId);
        if (row.Merged) throw new InvalidOperationException("That site was merged into another one. Archive the site it was merged into.");
        if (row.Archived is not null) throw new InvalidOperationException("That site is archived already.");
        var day = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        Db.Execute(transaction, "UPDATE Sites SET ArchivedDate = $at, ArchivedBy = $by, ArchivedReason = $why WHERE ID = $id",
            ("$at", day), ("$by", GlobalConfig.currentUser?.DisplayName), ("$why", why), ("$id", siteId));
        AuditTrail.Record(transaction, "Site", siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, Field, null, why is null ? "Yes" : $"Yes: {why}");
        alsoRecord?.Invoke(transaction);
        transaction.Commit();
    }

    /// <summary>Puts the site back in use: its due dates, follow-ups, plans and client pages are as they were.</summary>
    public static void Restore(int siteId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = Read(transaction, siteId);
        if (row.Archived is null) throw new InvalidOperationException("That site is not archived.");
        Db.Execute(transaction, "UPDATE Sites SET ArchivedDate = NULL, ArchivedBy = NULL, ArchivedReason = NULL WHERE ID = $id", ("$id", siteId));
        AuditTrail.Record(transaction, "Site", siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, Field, "Yes", "No");
        transaction.Commit();
    }

    private static (string? Archived, bool Merged) Read(SqliteTransaction transaction, int siteId) =>
        Db.Query(transaction, "SELECT ArchivedDate, MergedIntoID FROM Sites WHERE ID = $id", r => (Found: true, Archived: r.Str(0), Merged: r.Int(1) is not null), ("$id", siteId)).FirstOrDefault()
            is { Found: true } row ? (row.Archived, row.Merged) : throw new InvalidOperationException("That site no longer exists.");

    /// <summary>The archived sites by name, with what a search in the list matches (the site, its place and its units).</summary>
    public static List<ArchivedSite> All()
    {
        var sites = EquipmentManager.GetAllSites().Where(s => s.IsArchived && s.SiteID is not null).ToList();
        if (sites.Count == 0) return [];
        var units = EquipmentManager.GetAllUnits().ToLookup(u => u.SiteID);
        var tests = Db.Query("SELECT UnitID, COUNT(*) FROM TestSessions GROUP BY UnitID", r => (Unit: r.Int(0) ?? 0, Count: r.GetInt32(1))).ToDictionary(t => t.Unit, t => t.Count);
        return sites.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s =>
        {
            var mine = units[s.SiteID].ToList();
            var words = new[] { s.Name, s.Shortcode, s.FacilityName, s.City, s.State, s.ArchivedReason }.Concat(mine.SelectMany(u => new[] { u.Make, u.Model, u.SerialNumber, u.Room, u.Modality }));
            return new ArchivedSite(s, mine.Count, mine.Sum(u => tests.GetValueOrDefault(u.id ?? 0)), string.Join('\n', words.Where(w => !string.IsNullOrWhiteSpace(w))));
        }).ToList();
    }

    /// <summary>True when a personal reminder is about a record of an archived site: it waits until the site is restored.</summary>
    internal static bool Hides(ReminderKind kind, string uid)
    {
        var sql = kind switch
        {
            ReminderKind.Unit => $"SELECT 1 FROM Units x WHERE lower(x.Uid) = $u AND NOT {LiveRecords.UnitId("x.ID")}",
            ReminderKind.Site => $"SELECT 1 FROM Sites x WHERE lower(x.Uid) = $u AND NOT {LiveRecords.SiteId("x.ID")}",
            ReminderKind.Test => $"SELECT 1 FROM TestSessions x WHERE lower(x.Uid) = $u AND NOT {LiveRecords.UnitId("x.UnitID")}",
            ReminderKind.FollowUp => $"SELECT 1 FROM TestIssues x JOIN TestSessions s ON s.ID = x.SessionID WHERE lower(x.Uid) = $u AND NOT {LiveRecords.UnitId("s.UnitID")}",
            ReminderKind.Document => $"SELECT 1 FROM SiteDocuments x WHERE lower(x.Uid) = $u AND NOT {LiveRecords.SiteId("x.SiteID")}",
            _ => null
        };
        return sql is not null && Db.Query(sql, _ => true, ("$u", uid.ToLowerInvariant())).Any();
    }
}
