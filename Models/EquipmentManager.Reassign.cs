using System;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>Reassign (Physicist Workload): one primary physicist for every unit of a site.</summary>
public static partial class EquipmentManager
{
    public const string ReassignRefusal = "Only an administrator can reassign a site's units to another physicist.";

    /// <summary>
    /// Sets the Primary physicist of every unit of the site (retired ones too) and of the site itself to
    /// <paramref name="physicist"/> (blank clears it), in one transaction; each changed unit and the site get an Owner
    /// change in the audit trail, as a unit or site edit does. Administrators only. Returns the number of units changed.
    /// </summary>
    public static int ReassignSite(int siteId, string? physicist, User actor)
    {
        ClientAccess.EnsureCanEdit();
        if (!Permissions.Has(actor, Permission.ReassignUnits)) throw new UnauthorizedAccessException(ReassignRefusal);
        var owner = physicist.NullIfBlank();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var siteOwner = Db.Query(transaction, "SELECT Owner FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", siteId));
        if (siteOwner.Count == 0) throw new InvalidOperationException("That site no longer exists.");
        var units = Db.Query(transaction, "SELECT ID, Owner FROM Units WHERE SiteID = $id AND MergedIntoID IS NULL ORDER BY ID",
                r => (Id: r.GetInt32(0), Owner: r.Str(1)), ("$id", siteId))
            .Where(u => u.Owner != owner).ToList();
        foreach (var (id, before) in units)
        {
            Db.Execute(transaction, "UPDATE Units SET Owner = $owner WHERE ID = $id", ("$owner", owner), ("$id", id));
            AuditTrail.RecordChanges(transaction, UnitEntity, Text(id), new (string, string?, string?)[] { ("Owner", before, owner) });
        }

        if (siteOwner[0] != owner)
        {
            Db.Execute(transaction, "UPDATE Sites SET Owner = $owner WHERE ID = $id", ("$owner", owner), ("$id", siteId));
            AuditTrail.RecordChanges(transaction, SiteEntity, Text(siteId), new (string, string?, string?)[] { ("Owner", siteOwner[0], owner) });
        }

        transaction.Commit();
        return units.Count;
    }
}
