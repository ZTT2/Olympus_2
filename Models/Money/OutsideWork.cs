using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Money;

/// <summary>A visit or a test that a person marked as outside the client's agreement, with the reason (Q30).</summary>
/// <param name="SessionId">The test; null for a whole visit.</param>
public sealed record OutsideWorkMark(int Id, int SiteId, DateTime Day, int? SessionId, string Reason, string? MarkedBy, DateTime? MarkedDate);

/// <summary>
/// The marks for work outside an agreement (table <c>OutsideWork</c>, synced, staff only): on a visit (a site and a day) or on one test. Any staff
/// account sets and clears them. A mark blocks nothing; a draft invoice shows it.
/// </summary>
public static class OutsideWork
{
    public const string Entity = "OutsideWork";
    private const string Visit = "Visit", Test = "Test";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS OutsideWork (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Kind  TEXT NOT NULL,
                                   SiteID  INTEGER NOT NULL,
                                   VisitDate  TEXT NOT NULL,
                                   SessionID  INTEGER,
                                   Reason  TEXT NOT NULL,
                                   MarkedBy  TEXT,
                                   MarkedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_OutsideWork_Visit ON OutsideWork(SiteID, VisitDate);
                               CREATE INDEX IF NOT EXISTS IX_OutsideWork_Session ON OutsideWork(SessionID);
                               """);
    }

    /// <summary>The marks of a visit: on the visit itself and on its tests. A mark of a test that is gone is left out.</summary>
    public static List<OutsideWorkMark> OfVisit(int siteId, DateTime day) => Read("o.SiteID = $s AND o.VisitDate = $d", ("$s", siteId), ("$d", day.ToIsoDay()));

    public static OutsideWorkMark? OfTest(int sessionId) => Read("o.SessionID = $t", ("$t", sessionId)).FirstOrDefault();

    private static List<OutsideWorkMark> Read(string where, params (string, object?)[] parameters)
    {
        if (!PriceAccess.IsStaff) return [];
        return Db.Query($"""
                         SELECT o.ID, o.SiteID, o.VisitDate, o.SessionID, o.Reason, o.MarkedBy, o.MarkedDate FROM OutsideWork o
                         WHERE {where} AND (o.Kind = '{Visit}' OR o.SessionID IN (SELECT ID FROM TestSessions)) ORDER BY o.MarkedDate DESC, o.ID DESC
                         """, r => new OutsideWorkMark(r.GetInt32(0), r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Int(3), r.Str(4) ?? string.Empty, r.Str(5), r.Date(6)), parameters);
    }

    public static void MarkVisit(int siteId, DateTime day, string? reason) => Mark(Visit, siteId, day, null, reason);

    public static void MarkTest(int sessionId, string? reason)
    {
        var test = Db.Query("SELECT CAST(u.SiteID AS INTEGER), t.TestDate FROM TestSessions t JOIN Units u ON u.ID = t.UnitID WHERE t.ID = $t", r => (Site: r.Int(0), Day: r.Date(1)), ("$t", sessionId));
        if (test is not [{ Site: { } site, Day: { } day }, ..]) throw new InvalidOperationException("Save the test first: it needs a unit at a site and a test date.");
        Mark(Test, site, day, sessionId, reason);
    }

    private static void Mark(string kind, int siteId, DateTime day, int? sessionId, string? reason)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Type why this work is outside the agreement.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var stored = Find(transaction, kind, siteId, day, sessionId);
        (string, object?)[] values = [("$k", kind), ("$s", siteId), ("$d", day.ToIsoDay()), ("$t", sessionId), ("$r", reason.Trim()), ("$by", AuditTrail.CurrentUserName), ("$at", MoneyDocumentStore.Now)];
        if (stored.Count == 0)
        {
            var id = Db.Insert(transaction, "INSERT INTO OutsideWork (Kind, SiteID, VisitDate, SessionID, Reason, MarkedBy, MarkedDate) VALUES ($k, $s, $d, $t, $r, $by, $at)", values);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null, $"{day.ToIsoDay()}: {reason.Trim()}");
        }
        else if (stored[0].Reason != reason.Trim())
        {
            Db.Execute(transaction, "UPDATE OutsideWork SET Reason = $r, MarkedBy = $by, MarkedDate = $at WHERE ID = $id", ("$r", reason.Trim()), ("$by", AuditTrail.CurrentUserName), ("$at", MoneyDocumentStore.Now),
                ("$id", stored[0].Id));
            AuditTrail.RecordChanges(transaction, Entity, stored[0].Id.ToString(CultureInfo.InvariantCulture), [("Reason", stored[0].Reason, reason.Trim())]);
        }

        transaction.Commit();
    }

    /// <summary>Takes the mark off; two computers may each have made one, so all of them go.</summary>
    public static void ClearVisit(int siteId, DateTime day) => Clear(Visit, siteId, day, null);

    public static void ClearTest(int sessionId) => Clear(Test, 0, default, sessionId);

    private static void Clear(string kind, int siteId, DateTime day, int? sessionId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var (id, reason) in Find(transaction, kind, siteId, day, sessionId))
        {
            Db.Execute(transaction, "DELETE FROM OutsideWork WHERE ID = $id", ("$id", id));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Reason", reason, null);
        }

        transaction.Commit();
    }

    private static List<(int Id, string? Reason)> Find(SqliteTransaction transaction, string kind, int siteId, DateTime day, int? sessionId) =>
        kind == Test
            ? Db.Query(transaction, "SELECT ID, Reason FROM OutsideWork WHERE SessionID = $t ORDER BY ID DESC", r => (r.GetInt32(0), r.Str(1)), ("$t", sessionId))
            : Db.Query(transaction, "SELECT ID, Reason FROM OutsideWork WHERE Kind = $k AND SiteID = $s AND VisitDate = $d ORDER BY ID DESC", r => (r.GetInt32(0), r.Str(1)), ("$k", kind), ("$s", siteId), ("$d", day.ToIsoDay()));

    /// <summary>The marks go with their test.</summary>
    internal static void DeleteForSession(SqliteTransaction transaction, int sessionId) => Db.Execute(transaction, "DELETE FROM OutsideWork WHERE SessionID = $t", ("$t", sessionId));

    internal static void DeleteForSite(SqliteTransaction transaction, int siteId) => Db.Execute(transaction, "DELETE FROM OutsideWork WHERE SiteID = $s", ("$s", siteId));
}
