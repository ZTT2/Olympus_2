using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a client account's write to a table of <see cref="ClientWrites"/> (D305). Allowed only when a
/// rule covers it (<see cref="ClientWrites.ColumnProblem"/>: columns, states and the account's own link), the record's site
/// is one of the account's sites, every link the client set points at a live record of that same site (or at the account
/// itself), a QC record's check belongs to its unit, and a technologist-only rule meets a technologist's account. Anything
/// else is refused (<c>forbidden</c>), as a non-administrator's change to an administrator-only table is (D297).
/// </summary>
public static class ClientWriteCheck
{
    /// <summary>True when the client account may write <paramref name="merged"/> over <paramref name="stored"/>.</summary>
    public static bool Allows(Account account, TableDef table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload,
        IRowWriter rows)
    {
        if (account.UserUid is not { } me) return false;
        if (stored is { Deleted: true }) return false;   // a deleted record never comes back from a client
        var kind = stored is null ? ClientWriteKind.Insert : ClientWriteKind.Update;
        if (ClientWrites.Find(table.Name, kind) is not { } rule) return false;

        // No aggregate children on these tables: a client never sends any.
        if (SyncPayload.Children(merged) is { Count: > 0 } kids && kids.Any(k => k.Value is JsonArray { Count: > 0 })) return false;

        var row = SyncPayload.Row(merged);
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        if (ClientWrites.ColumnProblem(rule, row, before, me) is not null) return false;

        if (rows.Find(me) is not { Deleted: false } user) return false;
        var userRow = SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject());
        if (rule.TechnologistOnly && !ClientWrites.IsTechnologist(userRow)) return false;

        var sites = ClientScopes.SitesOf(user);
        var site = stored?.SiteUid ?? RowDerivation.SiteUid(rows, table, uid, row);
        if (site is null || !sites.Contains(site)) return false;

        foreach (var column in table.Columns.Where(c => c.Kind == ColumnKind.Link && rule.Allows(c.Name)))
        {
            if (SyncPayload.LinkUid(row, column.Name) is not { } target) continue;
            if (string.Equals(column.Target, "Users", StringComparison.OrdinalIgnoreCase))
            {
                if (target != me) return false;
                continue;
            }
            if (rows.Find(target) is not { Deleted: false } linked || !string.Equals(linked.Table, column.Target, StringComparison.OrdinalIgnoreCase))
                return false;
            if (linked.SiteUid != site) return false;
        }

        if (rule.SameParent is { } same
            && (SyncPayload.LinkUid(row, same.Link) is not { } child || rows.Find(child)?.ParentUid != SyncPayload.LinkUid(row, same.Parent)))
            return false;
        return true;
    }
}
