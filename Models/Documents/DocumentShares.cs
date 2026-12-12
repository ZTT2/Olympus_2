using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Documents;

/// <summary>
/// Documents shared with client sites (RES.14): staff share a Resources document with a site; the site's client accounts read it
/// in their Client Report Viewer (Documents tab), read-only. A client account sees only the shares of its own sites (the same rule as
/// the service's row filter: <c>ResourceShares</c> is site-scoped).
/// </summary>
public static class DocumentShares
{
    /// <summary>The IDs of the sites a document is shared with.</summary>
    public static HashSet<int> SitesOf(int resourceId) =>
        Db.Query("SELECT SiteID FROM ResourceShares WHERE ResourceID = $r", reader => reader.GetInt32(0), ("$r", resourceId)).ToHashSet();

    /// <summary>Shares the document with exactly <paramref name="siteIds"/> (staff only); audited per site added or removed.</summary>
    public static void SetSites(ResourceItem document, IEnumerable<int> siteIds)
    {
        ClientAccess.EnsureCanEdit();
        if (document.Id is not { } id) throw new ArgumentException("Save the document before sharing it.", nameof(document));
        var wanted = siteIds.ToHashSet();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var current = Db.Query(transaction, "SELECT SiteID FROM ResourceShares WHERE ResourceID = $r", reader => reader.GetInt32(0), ("$r", id))
            .ToHashSet();
        foreach (var site in current.Except(wanted))
        {
            Db.Execute(transaction, "DELETE FROM ResourceShares WHERE ResourceID = $r AND SiteID = $s", ("$r", id), ("$s", site));
            AuditTrail.Record(transaction, DocumentLibraryTables.DocumentEntity, Key(id), AuditTrail.Changed, "SharedWithSite", Key(site), null);
        }
        foreach (var site in wanted.Except(current))
        {
            Db.Insert(transaction, "INSERT INTO ResourceShares (ResourceID, SiteID, SharedBy, SharedAt) VALUES ($r, $s, $by, $at)",
                ("$r", id), ("$s", site), ("$by", GlobalConfig.currentUser?.DisplayName), ("$at", DateTime.UtcNow));
            AuditTrail.Record(transaction, DocumentLibraryTables.DocumentEntity, Key(id), AuditTrail.Changed, "SharedWithSite", null, Key(site));
        }
        transaction.Commit();
    }

    private static string Key(int id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The documents shared with a site, for the signed-in account: nothing when the account may not see the site (a client account
    /// sees only its own sites).
    /// </summary>
    public static List<ResourceItem> ForSite(int siteId)
    {
        if (ClientAccess.VisibleSiteIds(GlobalConfig.currentUser) is { } visible && !visible.Contains(siteId)) return new List<ResourceItem>();
        var ids = Db.Query("SELECT ResourceID FROM ResourceShares WHERE SiteID = $s", reader => reader.GetInt32(0), ("$s", siteId)).ToHashSet();
        return ids.Count == 0
            ? new List<ResourceItem>()
            : ReferenceDataManager.GetResources().Where(r => r.Id is { } id && ids.Contains(id))
                .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
