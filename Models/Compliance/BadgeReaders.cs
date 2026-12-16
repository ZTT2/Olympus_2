using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>A physicist who may read the badge doses of one site, and who gave the right.</summary>
public sealed record BadgeReader(int Id, int SiteId, int UserId, string Person, DateTime? Granted, string? GrantedBy);

/// <summary>
/// Who may read a site's badge doses besides administrators (Q45; table <c>BadgeReaders</c>, synced, administrator-written). The right is a physicist's account on a site, by the
/// account's id here and its Uid on the sync service. A name gives no right: the site's primary physicist (<c>Sites.Owner</c>) is only text, and a physicist can change it. A merge of
/// sites gives nobody a new right: the right stays on the site it was given for, so after a merge an administrator gives it again on the site that stays.
/// </summary>
public static class BadgeReaders
{
    public const string Refusal = "Only an administrator can give or take away the right to read badge doses.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS BadgeReaders (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   UserID  INTEGER NOT NULL,
                                   GrantedDate  TEXT,
                                   GrantedBy  TEXT,
                                   UNIQUE(SiteID, UserID));
                               """);
    }

    /// <summary>True when the physicist holds the right on exactly this site (a merged site's right does not follow it).</summary>
    public static bool Holds(int userId, int siteId) =>
        Db.ScalarLong(Db.Open(), "SELECT COUNT(*) FROM BadgeReaders WHERE SiteID = $s AND UserID = $u", ("$s", siteId), ("$u", userId)) > 0;

    public static HashSet<int> SitesOf(int userId) =>
        Db.Query("SELECT SiteID FROM BadgeReaders WHERE UserID = $u", r => r.Int(0) ?? 0, ("$u", userId)).ToHashSet();

    public static List<BadgeReader> For(User? viewer, int siteId)
    {
        if (viewer is not { IsAdministrator: true }) throw new UnauthorizedAccessException(Refusal);
        return Db.Query("""
                        SELECT b.ID, b.SiteID, b.UserID, u.FirstName, u.LastName, u.Username, b.GrantedDate, b.GrantedBy
                        FROM BadgeReaders b LEFT JOIN Users u ON u.ID = b.UserID WHERE b.SiteID = $s ORDER BY u.LastName, u.FirstName
                        """, r => new BadgeReader(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, Olympus.Sync.Contracts.ClientWrites.DisplayName(r.Str(3), r.Str(4), r.Str(5)), r.Date(6), r.Str(7)), ("$s", siteId));
    }

    /// <summary>Gives a physicist the right on one site. Administrators only; only a physicist account takes it (an administrator reads every site already).</summary>
    public static void Grant(User? actor, int siteId, int userId)
    {
        if (actor is not { IsAdministrator: true }) throw new UnauthorizedAccessException(Refusal);
        using var connection = Db.Open();
        var level = Db.QueryFirst(connection, "SELECT AccessLevel FROM Users WHERE ID = $u", r => r.Int(0), ("$u", userId));
        if (level != AccessLevels.Physicist) throw new InvalidOperationException("Only a physicist account takes this right. Administrators read every site already.");
        if (Db.ScalarLong(connection, $"SELECT COUNT(*) FROM Sites s WHERE s.ID = $s AND {LiveRecords.Site("s")}", ("$s", siteId)) == 0) throw new InvalidOperationException("That site is archived or merged. Give the right on the site that stays.");
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "INSERT OR IGNORE INTO BadgeReaders (SiteID, UserID, GrantedDate, GrantedBy) VALUES ($s, $u, $d, $by)",
                ("$s", siteId), ("$u", userId), ("$d", DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$by", actor.DisplayName)) > 0)
            AuditTrail.Record(transaction, "Site", siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Badge dose access", null, "Right given");
        transaction.Commit();
    }

    public static void Revoke(User? actor, int siteId, int userId)
    {
        if (actor is not { IsAdministrator: true }) throw new UnauthorizedAccessException(Refusal);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "DELETE FROM BadgeReaders WHERE SiteID = $s AND UserID = $u", ("$s", siteId), ("$u", userId)) > 0)
            AuditTrail.Record(transaction, "Site", siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Badge dose access", null, "Right taken away");
        transaction.Commit();
    }
}
