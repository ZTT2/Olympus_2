using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Who reads a staff badge result (Q45). A worker's dose is confidential personal data of a client: only administrators, and physicists whom an
/// administrator gave the right for that site, pull it. The right is a <c>BadgeReaders</c> row (the site's Uid and the account's Uid), written by
/// administrators only (<see cref="AdministratorTables"/>). Names give no right: <c>Sites.Owner</c> and a display name are text any physicist can
/// change. A merge of sites gives nobody a new right: the result of a merged site is read through the site that stays, and the right must be
/// given on that site after the merge. No other physicist, trainee or client account gets the row, a delete for it that names nobody, or a push
/// answer that holds it. A site nobody was named for is read by administrators only.
/// </summary>
public static class ComplianceReadCheck
{
    /// <summary>Says whether the account has the right on the site (both by Uid); the two stores answer it each their own way.</summary>
    public delegate bool RightLookup(string siteUid, string userUid);

    /// <summary>The right as the writer of a push reads it.</summary>
    public static RightLookup From(IRowWriter rows) => (site, user) =>
        rows.LiveWithKey(ComplianceWrites.Readers, NaturalKey(site, user), string.Empty) is { Deleted: false };

    /// <summary>The right as a pull reads it.</summary>
    public static RightLookup From(IRowStore store) => (site, user) =>
        store.LiveOfSite(ComplianceWrites.Readers, site).Any(r => !r.Deleted
            && SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(r.Payload)!.AsObject()), "SiteID") is { } rawSite && string.Equals(rawSite, site, StringComparison.OrdinalIgnoreCase)   // the Uid it was written with: a merge moves the derived site, never the right
            && SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(r.Payload)!.AsObject()), "UserID") is { } uid
            && string.Equals(uid, user, StringComparison.OrdinalIgnoreCase));

    /// <summary>The natural key of a <c>BadgeReaders</c> row (the catalogue's SiteID and UserID, as <see cref="RowDerivation.NaturalKey"/> joins them).</summary>
    public static string NaturalKey(string siteUid, string userUid) => string.Join('\u001f', siteUid.ToLowerInvariant(), userUid.ToLowerInvariant());

    /// <summary>True when <paramref name="row"/> is a badge result that <paramref name="account"/> may not read.</summary>
    public static bool IsHidden(StoredRow row, Account account, Func<string, StoredRow?> find, RightLookup right)
    {
        if (!string.Equals(row.Table, ComplianceWrites.Badges, StringComparison.OrdinalIgnoreCase)) return false;
        return !MayRead(account, row.SiteUid, find, right);
    }

    public static bool MayRead(Account account, string? siteUid, Func<string, StoredRow?> find, RightLookup right)
    {
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        if (account.AccessLevel != AccessLevel.Physicist || siteUid is null || account.UserUid is not { } me) return false;
        if (find(me) is not { Deleted: false }) return false;
        // The result of a merged site stands under the site that stays; the right must be on that one.
        return right(MergedRecords.SiteOf(find, siteUid), me);
    }
}
