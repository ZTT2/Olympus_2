using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>A site group (Q31): it holds sites and other groups. <see cref="ParentId"/> is the group it is in, null at the top.</summary>
public sealed record HealthSystem(int Id, string Name, string? Notes, int? ParentId = null, string? Kind = null)
{
    /// <summary>The record's key on every computer: a saved filter names the group by it, so a rename or a move keeps the filter.</summary>
    public string Uid { get; init; } = string.Empty;

    /// <summary>Added by Add Demonstration Data; only that data's removal deletes it.</summary>
    public bool IsDemonstration { get; init; }
}

/// <summary>A group as an editor opened it. Only what the user changed since is saved: a sync run may bring a move or a site while the dialog is open.</summary>
public sealed record HealthSystemAsOpened(HealthSystem System, int? ParentId, IReadOnlyCollection<int> SiteIds);

/// <summary>What a delete of a group leaves behind: its sites and its groups go up to <see cref="Parent"/> (null: they are in no group).</summary>
public sealed record HealthSystemDeletion(string Name, string? Parent, int Sites, int Groups);

/// <summary>
/// The site groups: a name, an optional kind, the group it is in, and the sites that belong to it (<c>Sites.HealthSystemID</c>, one group
/// per site). On screen a "site group". Staff only: it never reaches a client account, which sees its own sites and nothing of the others,
/// and it gives no access rights. <see cref="HealthSystemTree"/> reads the groups as a tree.
/// </summary>
public static class HealthSystems
{
    public const string Entity = "HealthSystem";
    public const string SiteField = "HealthSystem";

    /// <summary>The kinds the editor suggests; any other text is allowed.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["Health system", "Region", "Network"];

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS HealthSystems (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   Notes  TEXT,
                                   CreatedBy  TEXT,
                                   CreatedDate  TEXT);
                               """);
        // A group in a group. No foreign key: a group pulled before its parent is shown at the top until the parent comes.
        Db.EnsureColumns(connection, "HealthSystems", ("ParentID", "INTEGER"), ("Kind", "TEXT"));
    }

    /// <summary>Every site group by name; none for an account that is not staff.</summary>
    public static List<HealthSystem> All()
    {
        if (GlobalConfig.currentUser is { CanUsePhysicistApplications: false }) return [];
        return Db.Query("SELECT ID, Name, Notes, ParentID, Kind, Uid, CreatedBy FROM HealthSystems ORDER BY Name COLLATE NOCASE, ID",
            r => new HealthSystem(r.GetInt32(0), r.GetString(1), r.Str(2), r.Int(3), r.Str(4)) { Uid = r.Str(5) ?? string.Empty, IsDemonstration = r.Str(6) == DemoDataService.Marker });
    }

    public static HealthSystem? Get(int id) => All().FirstOrDefault(s => s.Id == id);

    /// <summary>
    /// Adds (<paramref name="id"/> null) or changes a site group: its name, notes, kind and the group it is in, and the sites that belong to
    /// it (null: they stay as they are), in one transaction. Returns its row ID. A site moves here from another group. With
    /// <paramref name="opened"/> a value that the user left as it was opened stays as it is now; <paramref name="picture"/> is null when the
    /// user left the group's picture alone.
    /// </summary>
    public static int Save(int? id, string? name, string? notes, IReadOnlyCollection<int>? siteIds, int? parentId = null, string? kind = null, HealthSystemAsOpened? opened = null,
        SiteGroupImageChange? picture = null)
    {
        ClientAccess.EnsureCanEdit();
        var title = (name ?? string.Empty).Trim();
        if (title.Length == 0) throw new ArgumentException("Type the name of the site group.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var samePlace = false;
        if (opened is not null && id is { } open
            && Db.Query(transaction, "SELECT Name, Notes, Kind, ParentID FROM HealthSystems WHERE ID = $id", r => (Name: r.Str(0), Notes: r.Str(1), Kind: r.Str(2), Parent: r.Int(3)), ("$id", open)) is [var now])
        {
            if (title == opened.System.Name) title = now.Name ?? title;
            if (notes.NullIfBlank() == opened.System.Notes.NullIfBlank()) notes = now.Notes;
            if (kind.NullIfBlank() == opened.System.Kind.NullIfBlank()) kind = now.Kind;
            if (samePlace = parentId == opened.ParentId) parentId = now.Parent;
        }

        if (!samePlace) EnsureCanHold(transaction, id, parentId);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM HealthSystems WHERE Name = $n COLLATE NOCASE AND ID <> $id AND ParentID IS $p", ("$n", title), ("$id", id ?? 0), ("$p", parentId)) > 0)
            throw new ArgumentException(parentId is { } p ? $"A site group named \"{title}\" is in {NameOf(transaction, p)} already." : $"A site group named \"{title}\" exists already.");
        int key;
        if (id is { } existing)
        {
            key = existing;
            var before = Db.Query(transaction, "SELECT Name, Notes, Kind, ParentID FROM HealthSystems WHERE ID = $id", r => (Name: r.Str(0), Notes: r.Str(1), Kind: r.Str(2), Parent: r.Int(3)), ("$id", existing));
            if (before.Count == 0) throw new InvalidOperationException("This site group no longer exists.");
            var was = before[0];
            if ((was.Name, was.Notes, was.Kind, was.Parent) != (title, notes.NullIfBlank(), kind.NullIfBlank(), parentId))
                Db.Execute(transaction, "UPDATE HealthSystems SET Name = $n, Notes = $o, Kind = $k, ParentID = $p WHERE ID = $id", ("$n", title), ("$o", notes.NullIfBlank()), ("$k", kind.NullIfBlank()),
                    ("$p", parentId), ("$id", existing));
            AuditTrail.RecordChanges(transaction, Entity, Text(key), [("Name", was.Name, title), ("Notes", was.Notes, notes.NullIfBlank()), ("Kind", was.Kind, kind.NullIfBlank()),
                ("Parent", NameOrNull(transaction, was.Parent), NameOrNull(transaction, parentId))]);
        }
        else
        {
            key = Insert(transaction, title, notes.NullIfBlank(), kind.NullIfBlank(), parentId, AuditTrail.CurrentUserName);
        }

        if (siteIds is not null)
        {
            // Only the sites that change are written: an unchanged site is not sent again.
            foreach (var site in Db.Query(transaction, "SELECT ID, HealthSystemID FROM Sites WHERE MergedIntoID IS NULL", r => (Id: r.GetInt32(0), System: r.Int(1))))
            {
                var wanted = siteIds.Contains(site.Id);
                if (opened?.SiteIds.Contains(site.Id) == wanted) continue;   // a tick the user did not touch
                if (wanted && site.System != key) SetSite(transaction, site.Id, site.System, key);
                else if (!wanted && site.System == key) SetSite(transaction, site.Id, key, null);
            }
        }

        if (picture is not null) SiteGroupImages.Write(transaction, key, title, picture.Png);
        transaction.Commit();
        if (picture is not null) SiteGroupImages.RaiseChanged();
        return key;
    }

    internal static int Insert(SqliteTransaction transaction, string name, string? notes, string? kind, int? parentId, string? createdBy)
    {
        var key = (int)Db.Insert(transaction, "INSERT INTO HealthSystems (Name, Notes, Kind, ParentID, CreatedBy, CreatedDate) VALUES ($n, $o, $k, $p, $by, $at)", ("$n", name), ("$o", notes), ("$k", kind),
            ("$p", parentId), ("$by", createdBy), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, Entity, Text(key), AuditTrail.Created, null, null, name);
        return key;
    }

    /// <summary>Puts a group, with all that is in it, into another group (null: at the top).</summary>
    public static void Move(int id, int? parentId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        EnsureCanHold(transaction, id, parentId);
        SetParent(transaction, id, parentId);
        transaction.Commit();
    }

    /// <summary>Puts every one of <paramref name="siteIds"/> into a group (null: into none) in one transaction. Returns how many sites changed.</summary>
    public static int Assign(IReadOnlyCollection<int> siteIds, int? groupId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (groupId is { } g && NameOf(transaction, g) is null) throw new InvalidOperationException("This site group no longer exists.");
        var wanted = siteIds.ToHashSet();
        var changed = Db.Query(transaction, "SELECT ID, HealthSystemID FROM Sites WHERE MergedIntoID IS NULL", r => (Id: r.GetInt32(0), System: r.Int(1)))
            .Where(s => wanted.Contains(s.Id) && s.System != groupId).ToList();
        foreach (var site in changed) SetSite(transaction, site.Id, site.System, groupId);
        transaction.Commit();
        return changed.Count;
    }

    /// <summary>What <see cref="Delete"/> would move up; null when the group is gone.</summary>
    public static HealthSystemDeletion? Deletion(int id)
    {
        var tree = HealthSystemTree.Read();
        return tree.Find(id) is not { } node ? null : new HealthSystemDeletion(node.System.Name, node.Parent?.System.Name, tree.OwnSites(id).Count, node.Children.Count);
    }

    /// <summary>Removes a group. Its sites and the groups in it stay: they go up to the group it was in.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Delete(transaction, id);
        transaction.Commit();
        SiteGroupImages.RaiseChanged();
    }

    internal static void Delete(SqliteTransaction transaction, int id)
    {
        var name = NameOf(transaction, id);
        if (name is null) return;
        Money.ServiceAgreements.EnsureGroupFree(transaction, id, name);
        // A parent that is not here (deleted on another computer) is no parent to go up to.
        var parent = Db.Query(transaction, "SELECT p.ID FROM HealthSystems g JOIN HealthSystems p ON p.ID = g.ParentID WHERE g.ID = $id AND p.ID <> g.ID", r => (int?)r.GetInt32(0), ("$id", id)).FirstOrDefault();
        foreach (var site in Db.Query(transaction, "SELECT ID FROM Sites WHERE HealthSystemID = $id", r => r.GetInt32(0), ("$id", id)))
            SetSite(transaction, site, id, parent);
        foreach (var child in Db.Query(transaction, "SELECT ID FROM HealthSystems WHERE ParentID = $id AND ID <> $id", r => r.GetInt32(0), ("$id", id)))
            SetParent(transaction, child, child == parent ? null : parent);
        SiteGroupImages.DeleteWithGroup(transaction, id);   // before the group: its delete is sent as part of the group's
        Db.Execute(transaction, "DELETE FROM HealthSystems WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, Text(id), AuditTrail.Deleted, "Name", name, null);
    }

    /// <summary>Refuses a parent that is not here, a loop and more than <see cref="HealthSystemTree.MaxLevels"/> levels.</summary>
    private static void EnsureCanHold(SqliteTransaction transaction, int? id, int? parentId)
    {
        if (parentId is not { } parent) return;
        var parents = Db.Query(transaction, "SELECT ID, ParentID FROM HealthSystems", r => (Id: r.GetInt32(0), Parent: r.Int(1))).ToDictionary(g => g.Id, g => g.Parent);
        if (!parents.ContainsKey(parent)) throw new ArgumentException("The group to put it in no longer exists.");
        if (HealthSystemTree.Refusal(parents, id, parent) is { } refusal) throw new ArgumentException(refusal);
    }

    private static void SetParent(SqliteTransaction transaction, int id, int? parentId)
    {
        var before = Db.Query(transaction, "SELECT ParentID FROM HealthSystems WHERE ID = $id", r => r.Int(0), ("$id", id));
        if (before.Count == 0) throw new InvalidOperationException("This site group no longer exists.");
        if (before[0] == parentId) return;
        Db.Execute(transaction, "UPDATE HealthSystems SET ParentID = $p WHERE ID = $id", ("$p", parentId), ("$id", id));
        AuditTrail.RecordChanges(transaction, Entity, Text(id), [("Parent", NameOrNull(transaction, before[0]), NameOrNull(transaction, parentId))]);
    }

    internal static void SetSite(SqliteTransaction transaction, int siteId, int? before, int? after)
    {
        Db.Execute(transaction, "UPDATE Sites SET HealthSystemID = $s WHERE ID = $id", ("$s", after), ("$id", siteId));
        AuditTrail.RecordChanges(transaction, "Site", Text(siteId), [(SiteField, NameOrNull(transaction, before), NameOrNull(transaction, after))]);
    }

    private static string? NameOrNull(SqliteTransaction transaction, int? id) => id is { } i ? NameOf(transaction, i) : null;

    internal static string? NameOf(SqliteTransaction transaction, int id) =>
        Db.Query(transaction, "SELECT Name FROM HealthSystems WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();

    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);
}
