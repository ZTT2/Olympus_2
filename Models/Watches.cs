using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Models;

/// <summary>One watch: an account follows a unit or a site (table <c>Watches</c>).</summary>
public sealed record Watch(int Id, int UserId, int? UnitId, int? SiteId);

/// <summary>A change by someone else at a watched unit or site, as the bell shows it (Q22).</summary>
public sealed record WatchChange(string Key, string Title, string Detail, string StateText, DateTime When, DashboardDestination? Destination);

/// <summary>Where an audit entry's record is: its unit, its site and a name (<see cref="WatchFeed.Locate"/>).</summary>
public sealed record WatchedPlace(int? UnitId, int? SiteId, string Label, int? SessionId = null, int? IssueId = null, int? DocumentId = null);

/// <summary>
/// Watch a unit or site (Q22): the account asks for a notice when someone else signs a test, opens a follow-up, changes a unit's
/// status or adds a document there. Own rows only (staff; synced for the person, never for client accounts). The notices are worked
/// out on this computer from the audit trail (<see cref="ChangeFeed"/>), never for the account's own changes, and only while the
/// account still sees the site (a client account, or one that was removed, gets nothing).
/// </summary>
public static class Watches
{
    public const string Table = "Watches";

    /// <summary>How far back the audit trail is read for watch notices.</summary>
    public const int Days = 3;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                              CREATE TABLE IF NOT EXISTS Watches (
                                  ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                  UserID  INTEGER NOT NULL,
                                  UnitID  INTEGER,
                                  SiteID  INTEGER,
                                  CreatedAt  TEXT NOT NULL);
                              CREATE INDEX IF NOT EXISTS IX_Watches_User ON Watches(UserID);
                              """);
    }

    public static List<Watch> For(int userId)
    {
        try
        {
            return Db.Query("SELECT ID, UserID, UnitID, SiteID FROM Watches WHERE UserID = $u", r => new Watch(r.GetInt32(0), r.GetInt32(1), r.Int(2), r.Int(3)), ("$u", userId));
        }
        catch (SqliteException)
        {
            return new List<Watch>();
        }
    }

    public static bool IsWatching(int userId, int? unitId, int? siteId) =>
        For(userId).Any(w => unitId is not null ? w.UnitId == unitId : w.SiteId == siteId && w.UnitId is null);

    /// <summary>Starts watching a unit or a site for the signed-in staff account (once; a second call changes nothing).</summary>
    public static void Add(int userId, int? unitId, int? siteId)
    {
        if (GlobalConfig.currentUser?.UserId != userId || ClientAccess.IsClient(GlobalConfig.currentUser))
            throw new UnauthorizedAccessException("Watch is for the signed-in staff account only.");
        if ((unitId is null) == (siteId is null)) throw new ArgumentException("Watch a unit or a site, not both.");
        if (IsWatching(userId, unitId, siteId)) return;
        Db.Execute("INSERT INTO Watches (UserID, UnitID, SiteID, CreatedAt) VALUES ($u, $unit, $site, $now)",
            ("$u", userId), ("$unit", unitId), ("$site", siteId), ("$now", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
    }

    public static void Remove(int userId, int? unitId, int? siteId) =>
        Db.Execute("DELETE FROM Watches WHERE UserID = $u AND ((UnitID IS NOT NULL AND UnitID = $unit) OR (UnitID IS NULL AND SiteID = $site))",
            ("$u", userId), ("$unit", unitId), ("$site", siteId));

    /// <summary>The account's watch notices, from the audit trail of the last <see cref="Days"/> days (none when it cannot see the watched site).</summary>
    public static List<WatchChange> Notices(User? user, DateTime nowLocal)
    {
        if (user?.UserId is not { } userId || !user.CanUsePhysicistApplications || ClientAccess.IsClient(user)) return new List<WatchChange>();
        try
        {
            var watches = For(userId);
            if (watches.Count == 0) return new List<WatchChange>();
            var entries = ChangeFeed.Entries(WatchFeed.Entities, nowLocal.ToUniversalTime().AddDays(-Days));
            return WatchFeed.Changes(entries, watches, AuditTrail.NameOf(user), WatchFeed.Locate, ClientAccess.VisibleSiteIds(user)).ToList();
        }
        catch (SqliteException)
        {
            return new List<WatchChange>();
        }
    }
}

/// <summary>Turns audit entries into watch notices (pure but for <see cref="Locate"/>, which tests replace).</summary>
public static class WatchFeed
{
    public static readonly string[] Entities = ["TestSession", "TestIssue", "Unit", "SiteDocument"];

    /// <summary>Finds the unit, site and name of an audited record; null when it is gone.</summary>
    public static WatchedPlace? Locate(string entity, string id)
    {
        if (!int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return null;
        switch (entity)
        {
            case "Unit":
                return Db.Query($"SELECT ID, SiteID, Make, Model FROM Units WHERE ID = $id AND {LiveRecords.Unit("Units")}",
                    r => new WatchedPlace(r.GetInt32(0), r.Int(1), $"{r.Str(2)} {r.Str(3)}".Trim()), ("$id", n)).FirstOrDefault();
            case "TestSession":
                return Db.Query($"SELECT s.ID, s.UnitID, u.SiteID, u.Make, u.Model FROM TestSessions s JOIN Units u ON u.ID = s.UnitID WHERE s.ID = $id AND {LiveRecords.Unit("u")}",
                    r => new WatchedPlace(r.GetInt32(1), r.Int(2), $"{r.Str(3)} {r.Str(4)}".Trim(), SessionId: r.GetInt32(0)), ("$id", n)).FirstOrDefault();
            case "TestIssue":
                return Db.Query($"SELECT i.ID, s.UnitID, u.SiteID, u.Make, u.Model FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID JOIN Units u ON u.ID = s.UnitID WHERE i.ID = $id AND {LiveRecords.Unit("u")}",
                    r => new WatchedPlace(r.GetInt32(1), r.Int(2), $"{r.Str(3)} {r.Str(4)}".Trim(), IssueId: r.GetInt32(0)), ("$id", n)).FirstOrDefault();
            case "SiteDocument":
                return Db.Query($"SELECT ID, SiteID, Title FROM SiteDocuments WHERE ID = $id AND {LiveRecords.SiteId("SiteID")}",
                    r => new WatchedPlace(null, r.GetInt32(1), r.Str(2) ?? "", DocumentId: r.GetInt32(0)), ("$id", n)).FirstOrDefault();
            default:
                return null;
        }
    }

    /// <summary>
    /// The notices: a test signed, a follow-up opened, a unit's service status changed or retired, a document added, at a watched unit
    /// (or any unit of a watched site), by anyone but <paramref name="ownName"/>, at a site in <paramref name="visibleSites"/> (null: all).
    /// </summary>
    public static IEnumerable<WatchChange> Changes(IReadOnlyList<ChangeFeedEntry> entries, IReadOnlyList<Watch> watches, string ownName,
        Func<string, string, WatchedPlace?> locate, IReadOnlySet<int>? visibleSites)
    {
        var units = watches.Where(w => w.UnitId is not null).Select(w => w.UnitId!.Value).ToHashSet();
        var sites = watches.Where(w => w.SiteId is not null && w.UnitId is null).Select(w => w.SiteId!.Value).ToHashSet();
        foreach (var e in entries)
        {
            if (string.Equals(e.UserName, ownName, StringComparison.OrdinalIgnoreCase)) continue;   // never for the account's own changes
            var (title, state) = Describe(e);
            if (title is null) continue;
            if (locate(e.Entity, e.EntityId) is not { } place) continue;
            var watchedUnit = place.UnitId is { } u && units.Contains(u);
            var watchedSite = place.SiteId is { } s && sites.Contains(s);
            if (!watchedUnit && !watchedSite) continue;
            if (visibleSites is not null && (place.SiteId is not { } site || !visibleSites.Contains(site))) continue;   // lost access: nothing
            var when = e.At.ToLocalTime();
            var detail = $"{place.Label} · {e.UserName} · {when.ToString("g", CultureInfo.CurrentCulture)}";
            var key = $"watch:{e.Entity}:{e.EntityId}:{e.At.ToUniversalTime():yyyyMMddHHmmss}:{state}";
            yield return new WatchChange(key, $"{title}: {place.Label}", detail, state, when, Destination(place));
        }
    }

    private static (string? Title, string State) Describe(ChangeFeedEntry e) => (e.Entity, e.Action, e.Field) switch
    {
        ("TestSession", AuditTrail.Signed, _) => ("Test signed", "Signed"),
        ("TestIssue", AuditTrail.Created, _) => ("Follow-up opened", "Opened"),
        ("Unit", AuditTrail.Changed, "ServiceStatus") => ("Unit status changed", $"{e.OldValue ?? "In service"} → {e.NewValue ?? "In service"}"),
        ("Unit", AuditTrail.Changed, "RetiredDate") => ("Unit retired", "Retired"),
        ("SiteDocument", AuditTrail.Created, _) => ("Document uploaded", "Uploaded"),
        _ => (null, "")
    };

    private static DashboardDestination? Destination(WatchedPlace p)
    {
        if (p.SiteId is not { } site) return null;
        if (p.IssueId is { } issue) return DashboardDestination.Hub(SiteWorkspaceRequest.FollowUp(site, p.UnitId, issue));
        if (p is { SessionId: { } session, UnitId: { } su }) return DashboardDestination.Hub(SiteWorkspaceRequest.Test(site, su, session));
        if (p.DocumentId is { } doc) return DashboardDestination.Hub(SiteWorkspaceRequest.Document(site, doc));
        return p.UnitId is { } unit ? DashboardDestination.Hub(SiteWorkspaceRequest.Unit(site, unit, WorkspaceTabKind.Overview))
            : DashboardDestination.Hub(SiteWorkspaceRequest.Site(site));
    }
}
