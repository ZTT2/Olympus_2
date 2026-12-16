using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>A contact's rating of one visit (Q48): 1 to 5 stars and a line. <see cref="SessionId"/> is the test whose report was acknowledged.</summary>
public sealed record VisitRating(int Id, int SiteId, int? SessionId, DateTime VisitDate, int Stars, string? Comment, int? RatedByUserId, string? RatedByName,
    DateTime RatedDate, DateTime? ModifiedDate)
{
    /// <summary>"4 of 5".</summary>
    public string StarsText => $"{Stars} of 5";

    /// <summary>The contact may change it for 7 days.</summary>
    public bool CanChange(DateTime now) => now - RatedDate <= TimeSpan.FromDays(SiteReportWrites.RatingDays);
}

/// <summary>The visits of a physicist that were rated: how many ratings, and their average (Q48).</summary>
public sealed record PhysicistRating(string Physicist, int Ratings, double Average)
{
    public string AverageText => Average.ToString("0.0", CultureInfo.CurrentCulture);
    public string CountText => Ratings.Plural("rating");
}

/// <summary>
/// Visit ratings (Q48, table <c>VisitRatings</c>, synced). A contact rates a visit (the tests of one day at its site) once a report of it is
/// acknowledged, and may change the rating for 7 days. A contact sees its own ratings only, never a sum: the sync service sends it no others.
/// The sums per physicist are for administrators, and for each physicist about themselves.
/// </summary>
public static class VisitRatings
{
    private const string Entity = "VisitRating";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS VisitRatings (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   SessionID  INTEGER,
                                   VisitDate  TEXT NOT NULL,
                                   Stars  INTEGER NOT NULL,
                                   Comment  TEXT,
                                   RatedByUserID  INTEGER,
                                   RatedByName  TEXT,
                                   RatedDate  TEXT NOT NULL,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_VisitRatings_Site ON VisitRatings(SiteID);
                               """);
    }

    private const string Columns = "ID, SiteID, SessionID, VisitDate, Stars, Comment, RatedByUserID, RatedByName, RatedDate, ModifiedDate";

    private static VisitRating Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2), r.Date(3) ?? DateTime.MinValue, r.Int(4) ?? 0, r.Str(5), r.Int(6),
        r.Str(7), VisitAnswers.Local(r.Date(8)) ?? DateTime.MinValue, VisitAnswers.Local(r.Date(9)));

    private static bool HasTable(SqliteConnection connection) => Db.TableExists(connection, "VisitRatings");

    /// <summary>The ratings an account may read one by one: a client its own, staff every one; trainees and nobody none. Newest visit first.</summary>
    public static List<VisitRating> Visible(User? viewer, int? siteId = null)
    {
        if (viewer?.UserId is not { } me || !(ClientAccess.IsClient(viewer) || viewer.CanUsePhysicistApplications)) return new List<VisitRating>();
        using var connection = Db.Open();
        if (!HasTable(connection)) return new List<VisitRating>();
        return Db.Query(connection, $"SELECT {Columns} FROM VisitRatings WHERE ($s IS NULL OR SiteID = $s) ORDER BY VisitDate DESC, ID DESC", Read, ("$s", siteId))
            .Where(r => !ClientAccess.IsClient(viewer) || r.RatedByUserId == me).ToList();
    }

    /// <summary>
    /// The sums per physicist: every physicist for an administrator, only their own for a physicist, none for anyone else. A visit counts for each
    /// physicist who tested at the site that day. With <paramref name="sites"/> only the visits of those sites count.
    /// </summary>
    public static List<PhysicistRating> ByPhysicist(User? viewer, IReadOnlySet<int>? sites = null)
    {
        if (viewer is null || !viewer.CanUsePhysicistApplications) return new List<PhysicistRating>();
        using var connection = Db.Open();
        if (!HasTable(connection)) return new List<PhysicistRating>();
        var rows = Db.Query(connection, """
                                        SELECT DISTINCT v.ID, v.Stars, TRIM(s.Physicist), v.SiteID FROM VisitRatings v
                                        JOIN Units u ON CAST(u.SiteID AS INTEGER) = v.SiteID
                                        JOIN TestSessions s ON s.UnitID = u.ID AND substr(s.TestDate, 1, 10) = substr(v.VisitDate, 1, 10)
                                        WHERE s.Status = 'Complete' AND TRIM(COALESCE(s.Physicist, '')) <> ''
                                        """, r => (Id: r.Int(0) ?? 0, Stars: r.Int(1) ?? 0, Physicist: r.Str(2) ?? string.Empty, Site: r.Int(3) ?? 0));
        return rows.Where(r => sites is null || sites.Contains(r.Site)).GroupBy(r => r.Physicist, StringComparer.OrdinalIgnoreCase)
            .Where(g => viewer.IsAdministrator || IsName(viewer, g.Key))
            .Select(g => new PhysicistRating(g.Key, g.Count(), g.Average(r => r.Stars)))
            .OrderBy(p => p.Physicist, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static bool IsName(User user, string name) =>
        string.Equals(user.DisplayName, name, StringComparison.OrdinalIgnoreCase) || string.Equals(user.Username?.Trim(), name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The signed-in client account rates the visit of an acknowledged report, or changes its rating of that visit within 7 days. Returns the
    /// rating's ID.
    /// </summary>
    public static int Rate(int sessionId, int stars, string? comment, DateTime now)
    {
        if (stars is < 1 or > 5) throw new ArgumentOutOfRangeException(nameof(stars), "Choose 1 to 5 stars.");
        var text = comment.NullIfBlank()?.Trim();
        if (text is { Length: > SiteReportWrites.MaxCommentLength }) throw new ArgumentException($"Keep the line under {SiteReportWrites.MaxCommentLength} characters.", nameof(comment));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var visit = Db.Query(transaction, """
                                          SELECT CAST(u.SiteID AS INTEGER), s.TestDate, d.AcknowledgedDate IS NOT NULL, s.UnitID FROM TestSessions s
                                          JOIN Units u ON u.ID = s.UnitID LEFT JOIN ReportDeliveries d ON d.SessionID = s.ID WHERE s.ID = $id AND s.Status = 'Complete'
                                          """, r => (Site: r.Int(0), Date: r.Date(1), Acknowledged: r.Bool(2) == true, Unit: r.Int(3)), ("$id", sessionId)).FirstOrDefault();
        var user = ClientAccess.EnsureClientOfSite(transaction, visit.Site);
        ClientAccess.EnsureInArea(transaction, user, visit.Unit);
        if (visit.Date is not { } day) throw new InvalidOperationException("That test has no date.");
        if (!visit.Acknowledged) throw new InvalidOperationException("Acknowledge the report first, then rate the visit.");

        var known = Db.Query(transaction, $"SELECT {Columns} FROM VisitRatings WHERE SiteID = $s AND substr(VisitDate, 1, 10) = $d AND RatedByUserID = $u", Read,
            ("$s", visit.Site), ("$d", day.ToIsoDay()), ("$u", user.UserId)).FirstOrDefault();
        int id;
        if (known is null)
        {
            id = (int)Db.Insert(transaction, """
                                             INSERT INTO VisitRatings (SiteID, SessionID, VisitDate, Stars, Comment, RatedByUserID, RatedByName, RatedDate)
                                             VALUES ($site, $session, $day, $stars, $comment, $user, $name, $now)
                                             """, ("$site", visit.Site), ("$session", sessionId), ("$day", day.ToIsoDay()), ("$stars", stars), ("$comment", text),
                ("$user", user.UserId), ("$name", user.DisplayName), ("$now", ClientWrites.Stamp(now)));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Stars", null, $"{stars} of 5, visit of {day.ToIsoDay()}");
        }
        else
        {
            id = known.Id;
            if (!known.CanChange(now)) throw new InvalidOperationException($"A rating can be changed for {SiteReportWrites.RatingDays} days.");
            if (known.Stars == stars && known.Comment == text) return id;
            Db.Execute(transaction, "UPDATE VisitRatings SET Stars = $stars, Comment = $comment, ModifiedDate = $now WHERE ID = $id",
                ("$stars", stars), ("$comment", text), ("$now", ClientWrites.Stamp(now)), ("$id", id));
            AuditTrail.RecordChanges(transaction, Entity, Key(id), new (string, string?, string?)[]
                { ("Stars", Key(known.Stars), Key(stars)), ("Comment", known.Comment, text) });
        }

        transaction.Commit();
        return id;
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    internal static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'VisitRatings'") == 0) return;
        Db.Execute(transaction, "DELETE FROM VisitRatings WHERE SiteID = $s", ("$s", siteId));
    }
}
