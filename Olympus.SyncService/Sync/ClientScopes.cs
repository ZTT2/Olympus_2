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

    /// <summary>
    /// The tables a trainee account reads whole, read-only (D338): the CBT library, so its own saved items, questions and notes
    /// have their CBT items on a computer only it syncs. It never writes them (<see cref="AccessRules"/>).
    /// </summary>
    public static IReadOnlyList<string> TraineeReadTables { get; } = ["CbtNodes", "CbtRelatedLinks"];

    /// <summary>Null for an administrator or physicist.</summary>
    public RowScope? For(Account account)
    {
        if (AccessLevel.IsStaff(account.AccessLevel)) return null;
        if (account.AccessLevel != AccessLevel.Trainee || account.UserUid is not { } me)
            return new RowScope(AssignedSites(account), SiteTables, GlobalTables, account.UserUid) { StaffOnlyTables = StaffOnlyTables };
        return new RowScope(AssignedSites(account), SiteTables, GlobalTables, me, TraineeReadTables, StaffAnswers: true) { StaffOnlyTables = StaffOnlyTables };
    }

    /// <summary>
    /// The planning tables (Q14, Q16): leave, its note, public holidays and cover for a colleague, and problem reports (Q23), are for staff accounts only, so a
    /// trainee or client account pulls none of them, also not a row that names it as the owner. The same for the pictures of the site groups (D378),
    /// money, compliance and the answers of service engineers (Q91).
    /// </summary>
    public static IReadOnlyList<string> StaffOnlyTables { get; } =
        [PlanningWriteCheck.TimeOff, PlanningWriteCheck.TimeOffNotes, PlanningWriteCheck.WorkCover, "PublicHolidays", ProblemReportRules.Table, SiteGroupImageRules.Table, .. MoneyTables.All, .. ComplianceWrites.StaffOnlyTables, EngineerFixes.Table];

    /// <summary>The site Uids in the account's synced <c>ClientSites</c>; none before its <c>Users</c> record has synced.</summary>
    public IReadOnlyList<string> AssignedSites(Account account)
    {
        if (account.UserUid is null || store.Find(account.UserUid) is not { Deleted: false } user) return [];
        return SitesOf(user, store.Find);
    }

    /// <summary>The site Uids a synced <c>Users</c> record lists in its <c>ClientSites</c>; a site merged into another one counts as that one (Q72).</summary>
    public static IReadOnlyList<string> SitesOf(StoredRow user, Func<string, StoredRow?> find)
    {
        var payload = JsonNode.Parse(user.Payload)!.AsObject();
        return SyncPayload.Children(payload)?["ClientSites"] is JsonArray sites
            ? sites.OfType<JsonObject>().Select(s => SyncPayload.LinkUid(s, "SiteID")).OfType<string>().Select(uid => MergedRecords.SiteOf(find, uid)).Distinct(StringComparer.Ordinal).ToArray()
            : [];
    }
}
