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
        wanted.UnionWith(Data.MergedLinks.MergedSitesOf(transaction, current, wanted));
        foreach (var site in current.Except(wanted))
        {
            Db.Execute(transaction, "DELETE FROM ResourceShares WHERE ResourceID = $r AND SiteID = $s", ("$r", id), ("$s", site));
            AuditTrail.Record(transaction, DocumentLibraryTables.DocumentEntity, Key(id), AuditTrail.Changed, "SharedWithSite", SiteName(transaction, site), null);
        }
        foreach (var site in wanted.Except(current))
        {
            Db.Insert(transaction, "INSERT INTO ResourceShares (ResourceID, SiteID, SharedBy, SharedAt) VALUES ($r, $s, $by, $at)",
                ("$r", id), ("$s", site), ("$by", GlobalConfig.currentUser?.DisplayName), ("$at", DateTime.UtcNow));
            AuditTrail.Record(transaction, DocumentLibraryTables.DocumentEntity, Key(id), AuditTrail.Changed, "SharedWithSite", null, SiteName(transaction, site));
        }
        UpdateFlag(transaction, id);
        transaction.Commit();
    }

    /// <summary>
    /// Keeps <c>Resources.SharedWithClients</c> true while the document has a share: the service gives client accounts only those
    /// documents (and their files), so an unshared document never reaches a client computer.
    /// </summary>
    internal static void UpdateFlag(Microsoft.Data.Sqlite.SqliteTransaction transaction, int resourceId) =>
        Db.Execute(transaction, "UPDATE Resources SET SharedWithClients = (SELECT COUNT(*) > 0 FROM ResourceShares WHERE ResourceID = $r) " +
                                "WHERE ID = $r AND SharedWithClients IS NOT (SELECT COUNT(*) > 0 FROM ResourceShares WHERE ResourceID = $r)", ("$r", resourceId));

    // The audit names the site, not its local ID, which differs on every computer.
    private static string SiteName(Microsoft.Data.Sqlite.SqliteTransaction transaction, int siteId) =>
        Db.Query(transaction, "SELECT SiteName FROM Sites WHERE ID = $s", reader => reader.IsDBNull(0) ? null : reader.GetString(0), ("$s", siteId)).FirstOrDefault() ?? Key(siteId);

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
            : ReferenceDataManager.GetResources().Where(r => r.Id is { } id && ids.Contains(id) && InArea(r))
                .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>A limited client account (Q77) sees the documents about its modalities and those about none (General).</summary>
    private static bool InArea(ResourceItem document) =>
        string.IsNullOrWhiteSpace(document.Modality) || ModalityGroup.FindResourceTab(document.Modality) is { IsGeneral: true }
        || ClientAccess.InArea(GlobalConfig.currentUser, document.Modality);
}
