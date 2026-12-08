using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// A client account's scope (§10.2): the sites its synced <c>Users</c> record lists in <c>ClientSites</c>, the catalogue's
/// client tables (site tables within those sites, global tables whole) and the rows it owns. Staff accounts have no scope
/// (everything).
/// </summary>
public sealed class ClientScopes(IRowStore store)
{
    /// <summary>Tables with a client row filter and a site path: pulled within the account's sites.</summary>
    public static IReadOnlyList<string> SiteTables { get; } =
        SyncSchema.Tables.Where(t => t is { IsRecord: true, ClientRows: not null, SitePath: not null }).Select(t => t.Name).ToArray();

    /// <summary>Tables with a client row filter and no site path: pulled whole (reference data, suites, releases).</summary>
    public static IReadOnlyList<string> GlobalTables { get; } =
        SyncSchema.Tables.Where(t => t is { IsRecord: true, ClientRows: not null, SitePath: null }).Select(t => t.Name).ToArray();

    /// <summary>Null for an administrator or physicist.</summary>
    public RowScope? For(Account account) =>
        AccessLevel.IsStaff(account.AccessLevel) ? null : new RowScope(AssignedSites(account), SiteTables, GlobalTables, account.UserUid);

    /// <summary>The site Uids in the account's synced <c>ClientSites</c>; none before its <c>Users</c> record has synced.</summary>
    public IReadOnlyList<string> AssignedSites(Account account)
    {
        if (account.UserUid is null || store.Find(account.UserUid) is not { Deleted: false } user) return [];
        return SitesOf(user);
    }

    /// <summary>The site Uids a synced <c>Users</c> record lists in its <c>ClientSites</c>.</summary>
    public static IReadOnlyList<string> SitesOf(StoredRow user)
    {
        var payload = JsonNode.Parse(user.Payload)!.AsObject();
        return SyncPayload.Children(payload)?["ClientSites"] is JsonArray sites
            ? sites.OfType<JsonObject>().Select(s => SyncPayload.LinkUid(s, "SiteID")).OfType<string>().Distinct(StringComparer.Ordinal).ToArray()
            : [];
    }
}
