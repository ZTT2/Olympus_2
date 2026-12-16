using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>When a signed test's report was sent to the site, and when the site acknowledged it.</summary>
public sealed record ReportDelivery(int SessionId, DateTime SentDate, DateTime? AcknowledgedDate)
{
    /// <summary>Sent and not acknowledged yet: the unit's work state is Report sent.</summary>
    public bool IsAwaitingAcknowledgement => AcknowledgedDate is null;
}

/// <summary>
/// Reads and records report deliveries (table <c>ReportDeliveries</c>, one row per test session). A signed test session
/// is locked, so the dates live in their own table and never change the session; Mark Sent and Mark Acknowledged set them.
/// </summary>
public static class ReportDeliveries
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ReportDeliveries (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SessionID  INTEGER NOT NULL UNIQUE,
                                   SentDate  TEXT NOT NULL,
                                   AcknowledgedDate  TEXT);
                               """);
    }

    /// <summary>The deliveries of a unit's test sessions, by session ID; empty when the table does not exist yet.</summary>
    public static Dictionary<int, ReportDelivery> ForUnit(int unitId) => Read(
        "SELECT d.SessionID, d.SentDate, d.AcknowledgedDate FROM ReportDeliveries d JOIN TestSessions s ON s.ID = d.SessionID WHERE s.UnitID = $u",
        ("$u", unitId));

    /// <summary>The deliveries of the test sessions of every unit of a site, by session ID (SWS-07); empty when the table does not exist yet.</summary>
    public static Dictionary<int, ReportDelivery> ForSite(int siteId) => Read(
        "SELECT d.SessionID, d.SentDate, d.AcknowledgedDate FROM ReportDeliveries d JOIN TestSessions s ON s.ID = d.SessionID " +
        "WHERE s.UnitID IN (SELECT ID FROM Units WHERE SiteID = $s)",
        ("$s", siteId));

    /// <summary>Every delivery, by session ID; empty when the table does not exist yet.</summary>
    public static Dictionary<int, ReportDelivery> All() =>
        Read("SELECT SessionID, SentDate, AcknowledgedDate FROM ReportDeliveries");

    private static Dictionary<int, ReportDelivery> Read(string sql, params (string Name, object? Value)[] parameters)
    {
        try
        {
            var result = new Dictionary<int, ReportDelivery>();
            foreach (var d in Db.Query(sql, r => new ReportDelivery(r.Int(0) ?? 0, r.Date(1) ?? DateTime.MinValue, r.Date(2)), parameters))
                result[d.SessionId] = d;
            return result;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 1 && e.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase))
        {
            return new Dictionary<int, ReportDelivery>();   // no delivery table in this database yet
        }
    }

    /// <summary>Records that the signed test's report was sent on <paramref name="date"/>. A second call changes the date.</summary>
    public static void MarkSent(int sessionId, DateTime date)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var signed = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE ID = $id AND SignedDate IS NOT NULL", ("$id", sessionId));
        if (signed == 0) throw new InvalidOperationException("Only a signed test's report can be marked as sent. Sign the test first.");
        var old = Db.Query(transaction, "SELECT SentDate, AcknowledgedDate FROM ReportDeliveries WHERE SessionID = $id", r => (Sent: r.Date(0), Acknowledged: r.Date(1)), ("$id", sessionId));
        if (old.Count > 0 && old[0].Acknowledged is { } acknowledged && date.Date > acknowledged.Date)
            throw new ArgumentException("The sent date can't be after the acknowledged date.", nameof(date));
        Db.Execute(transaction, """
                                INSERT INTO ReportDeliveries (SessionID, SentDate) VALUES ($id, $d)
                                ON CONFLICT (SessionID) DO UPDATE SET SentDate = excluded.SentDate
                                """, ("$id", sessionId), ("$d", date.Date));
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "ReportSentDate", old.Count > 0 && old[0].Sent is { } before ? Day(before) : null, Day(date));
        transaction.Commit();
    }

    /// <summary>Records that the site acknowledged the sent report on <paramref name="date"/>.</summary>
    public static void MarkAcknowledged(int sessionId, DateTime date)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var sent = Db.Query(connection, "SELECT SentDate, AcknowledgedDate FROM ReportDeliveries WHERE SessionID = $id",
            r => (Sent: r.Date(0), Acknowledged: r.Date(1)), ("$id", sessionId));
        if (sent.Count == 0) throw new InvalidOperationException("Mark the report as sent first.");
        if (sent[0].Sent is { } s && date.Date < s.Date)
            throw new ArgumentException("The acknowledged date can't be before the sent date.", nameof(date));
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "UPDATE ReportDeliveries SET AcknowledgedDate = $d WHERE SessionID = $id", ("$id", sessionId), ("$d", date.Date));
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "ReportAcknowledgedDate", sent[0].Acknowledged is { } before ? Day(before) : null, Day(date));
        transaction.Commit();
    }

    /// <summary>
    /// A client account acknowledges a signed, sent report of its own site (#18, D305): sets only the acknowledged date, only
    /// while it is empty. The physicist sees it as if Mark Acknowledged had been used; the audit row names the client account.
    /// </summary>
    public static void AcknowledgeAsClient(int sessionId, DateTime date)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var session = Db.Query(transaction, """
                                            SELECT CAST(u.SiteID AS INTEGER), s.SignedDate IS NOT NULL AND s.Status = 'Complete', s.UnitID
                                            FROM TestSessions s JOIN Units u ON u.ID = s.UnitID WHERE s.ID = $id
                                            """, r => (Site: r.Int(0), Signed: r.Bool(1) == true, Unit: r.Int(2)), ("$id", sessionId)).FirstOrDefault();
        ClientAccess.EnsureInArea(transaction, ClientAccess.EnsureClientOfSite(transaction, session.Site), session.Unit);   // Q77
        var sent = Db.Query(transaction, "SELECT SentDate, AcknowledgedDate FROM ReportDeliveries WHERE SessionID = $id",
            r => (Sent: r.Date(0), Acknowledged: r.Date(1)), ("$id", sessionId));
        if (!session.Signed || sent.Count == 0 || sent[0].Sent is null)
            throw new InvalidOperationException("Only a signed report that was sent to your site can be acknowledged.");
        if (sent[0].Acknowledged is not null) throw new InvalidOperationException("This report has already been acknowledged.");
        if (date.Date > DateTime.Today) throw new ArgumentException("The date can't be in the future.", nameof(date));
        var day = date.Date < sent[0].Sent!.Value.Date ? sent[0].Sent!.Value.Date : date.Date;   // never before it was sent
        Db.Execute(transaction, "UPDATE ReportDeliveries SET AcknowledgedDate = $d WHERE SessionID = $id AND AcknowledgedDate IS NULL",
            ("$id", sessionId), ("$d", day));
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "ReportAcknowledgedDate", null, Day(day));
        transaction.Commit();
    }

    private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
