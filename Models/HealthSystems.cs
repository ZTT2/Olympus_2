using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>A parent organisation that groups sites (Q31).</summary>
public sealed record HealthSystem(int Id, string Name, string? Notes);

/// <summary>
/// The health systems: a name, and the sites that belong to it (<c>Sites.HealthSystemID</c>, one system per site). Staff only: it
/// never reaches a client account, which sees its own sites and nothing of the others.
/// </summary>
public static class HealthSystems
{
    public const string Entity = "HealthSystem";
    public const string SiteField = "HealthSystem";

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
    }

    /// <summary>Every health system by name; none for an account that is not staff.</summary>
    public static List<HealthSystem> All()
    {
        if (GlobalConfig.currentUser is { CanUsePhysicistApplications: false }) return [];
        return Db.Query("SELECT ID, Name, Notes FROM HealthSystems ORDER BY Name COLLATE NOCASE", r => new HealthSystem(r.GetInt32(0), r.GetString(1), r.Str(2)));
    }

    public static HealthSystem? Get(int id) => All().FirstOrDefault(s => s.Id == id);

    /// <summary>
    /// Adds (<paramref name="id"/> null) or changes a health system and sets the sites that belong to it, in one transaction.
    /// Returns its row ID. A site moves here from another health system.
    /// </summary>
    public static int Save(int? id, string? name, string? notes, IReadOnlyCollection<int> siteIds)
    {
        ClientAccess.EnsureCanEdit();
        var title = (name ?? string.Empty).Trim();
        if (title.Length == 0) throw new ArgumentException("Type the name of the health system.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM HealthSystems WHERE Name = $n COLLATE NOCASE AND ID <> $id", ("$n", title), ("$id", id ?? 0)) > 0)
            throw new ArgumentException($"A health system named \"{title}\" exists already.");
        int key;
        if (id is { } existing)
        {
            key = existing;
            var before = Db.Query(transaction, "SELECT Name, Notes FROM HealthSystems WHERE ID = $id", r => (Name: r.Str(0), Notes: r.Str(1)), ("$id", existing));
            if (before.Count == 0) throw new InvalidOperationException("This health system no longer exists.");
            Db.Execute(transaction, "UPDATE HealthSystems SET Name = $n, Notes = $o WHERE ID = $id", ("$n", title), ("$o", notes.NullIfBlank()), ("$id", existing));
            AuditTrail.RecordChanges(transaction, Entity, Text(key), [("Name", before[0].Name, title), ("Notes", before[0].Notes, notes.NullIfBlank())]);
        }
        else
        {
            key = (int)Db.Insert(transaction, "INSERT INTO HealthSystems (Name, Notes, CreatedBy, CreatedDate) VALUES ($n, $o, $by, $at)", ("$n", title), ("$o", notes.NullIfBlank()),
                ("$by", AuditTrail.CurrentUserName), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
            AuditTrail.Record(transaction, Entity, Text(key), AuditTrail.Created, null, null, title);
        }

        // Only the sites that change are written: an unchanged site is not sent again.
        foreach (var site in Db.Query(transaction, "SELECT ID, HealthSystemID FROM Sites WHERE MergedIntoID IS NULL", r => (Id: r.GetInt32(0), System: r.Int(1))))
        {
            var wanted = siteIds.Contains(site.Id);
            if (wanted && site.System != key) SetSite(transaction, site.Id, site.System, key);
            else if (!wanted && site.System == key) SetSite(transaction, site.Id, key, null);
        }

        transaction.Commit();
        return key;
    }

    /// <summary>Removes a health system; its sites stay, without one.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var name = NameOf(transaction, id);
        if (name is null) return;
        foreach (var site in Db.Query(transaction, "SELECT ID FROM Sites WHERE HealthSystemID = $id", r => r.GetInt32(0), ("$id", id)))
            SetSite(transaction, site, id, null);
        Db.Execute(transaction, "DELETE FROM HealthSystems WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, Text(id), AuditTrail.Deleted, "Name", name, null);
        transaction.Commit();
    }

    private static void SetSite(SqliteTransaction transaction, int siteId, int? before, int? after)
    {
        Db.Execute(transaction, "UPDATE Sites SET HealthSystemID = $s WHERE ID = $id", ("$s", after), ("$id", siteId));
        AuditTrail.RecordChanges(transaction, "Site", Text(siteId), [(SiteField, before is { } b ? NameOf(transaction, b) : null, after is { } a ? NameOf(transaction, a) : null)]);
    }

    internal static string? NameOf(SqliteTransaction transaction, int id) =>
        Db.Query(transaction, "SELECT Name FROM HealthSystems WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();

    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);
}
