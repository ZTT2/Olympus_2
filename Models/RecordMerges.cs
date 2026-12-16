using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>What is merged (Q72): two sites or two units.</summary>
public enum MergeKind
{
    Site,
    Unit
}

/// <summary>Which record's value the kept record has after the merge.</summary>
public enum MergeTake
{
    Kept,
    Other,

    /// <summary>Both texts, the kept one first (notes only).</summary>
    Both
}

/// <summary>A value that differs between the two records. <paramref name="Key"/> names it in <see cref="RecordMerges.Merge"/>.</summary>
public sealed record MergeDifference(string Key, string Label, string? Kept, string? Other, bool CanTakeBoth, MergeTake Suggested);

/// <summary>What a record holds, by kind ("Tests", 41).</summary>
public sealed record MergeHolding(string Label, long Count);

/// <summary>One of the two records of a merge.</summary>
public sealed record MergeSide(int Id, string Name, string Detail, IReadOnlyList<MergeHolding> Holds, long SignedTests);

/// <summary>What the merge dialog shows before anything is changed.</summary>
public sealed record MergePreview(MergeKind Kind, MergeSide Kept, MergeSide Other, IReadOnlyList<MergeDifference> Differences, IReadOnlyList<string> Warnings);

/// <summary>A duplicate that was merged into a record, for the list with Undo.</summary>
public sealed record MergedRecord(MergeKind Kind, int Id, string Name, DateTime? Date, string? By);

/// <summary>
/// Merge Duplicate Site or Unit (Q72). The duplicate keeps its row, marked as merged into the kept record, and leaves every list; its
/// tests, documents and all other linked records stand under the kept record (<see cref="MergedLinks"/>). No linked record is
/// rewritten, so a signed test keeps its signature, hash and content. Only the kept record's own values change, as chosen.
/// <see cref="Undo"/> sets both records back.
/// </summary>
public static partial class RecordMerges
{
    public const string MergedIntoField = "MergedInto";
    public const string MergedFromField = "MergedFrom";

    private static string Table(MergeKind kind) => kind == MergeKind.Site ? "Sites" : "Units";
    private static string Entity(MergeKind kind) => kind == MergeKind.Site ? "Site" : "Unit";
    private static string Word(MergeKind kind) => kind == MergeKind.Site ? "site" : "unit";
    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>One moment of the database for a read; nothing is written in it.</summary>
    private static SqliteTransaction Reading(SqliteConnection connection) => connection.BeginTransaction(deferred: true);

    // ------------------------------------------------------------------ preview

    /// <summary>What each record holds and where they differ; throws <see cref="InvalidOperationException"/> when the two can't be merged.</summary>
    public static MergePreview Preview(MergeKind kind, int keptId, int otherId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        EnsureMergeable(transaction, kind, keptId, otherId);
        var kept = Side(transaction, kind, keptId);
        var other = Side(transaction, kind, otherId);
        return new MergePreview(kind, kept, other, Differences(transaction, kind, keptId, otherId), Warnings(transaction, kind, keptId, otherId, other));
    }

    private static void EnsureMergeable(SqliteTransaction transaction, MergeKind kind, int keptId, int otherId)
    {
        if (keptId == otherId) throw new InvalidOperationException($"Choose two different {Word(kind)}s.");
        foreach (var id in new[] { keptId, otherId })
        {
            var row = Db.Query(transaction, $"SELECT MergedIntoID FROM {Table(kind)} WHERE ID = $id", r => (Found: true, Merged: r.Int(0)), ("$id", id)).FirstOrDefault();
            if (!row.Found) throw new InvalidOperationException($"That {Word(kind)} no longer exists.");
            if (row.Merged is not null) throw new InvalidOperationException($"That {Word(kind)} was merged into another one already.");
        }

        if (kind == MergeKind.Unit)
        {
            var modalities = Db.Query(transaction, "SELECT DISTINCT LOWER(TRIM(Modality)) FROM Units WHERE ID IN ($a, $b)", r => r.Str(0), ("$a", keptId), ("$b", otherId));
            if (modalities.Count > 1) throw new InvalidOperationException("Only units of the same modality can be merged: their tests are not the same tests.");
            // The client accounts of one site would see the tests of the other (D361); the sync service refuses it too.
            if (SiteOf(transaction, keptId) != SiteOf(transaction, otherId))
                throw new InvalidOperationException("These units are at different sites. Move one of them to the other's site, or merge the two sites, then merge the units.");
        }
        else if (ClientRefusal(transaction, keptId, otherId) is { } refusal) throw new InvalidOperationException(refusal);
        else if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Sites WHERE ID IN ($a, $b) AND ArchivedDate IS NOT NULL", ("$a", keptId), ("$b", otherId)) > 0)
            throw new InvalidOperationException("One of these sites is archived. Restore it first, then merge.");
    }

    /// <summary>
    /// Why the signed-in account may not merge these sites or undo their merge, or null: with a client account at one of them, or at one merged
    /// into them, it changes what that account sees, so only an administrator does it (D361). The sync service has the same rule.
    /// </summary>
    private static string? ClientRefusal(SqliteTransaction transaction, int siteId, int otherId)
    {
        if (GlobalConfig.currentUser is not { IsAdministrator: false }) return null;
        var sites = "WITH RECURSIVE m(ID) AS (SELECT ID FROM Sites WHERE ID IN ($a, $b) UNION SELECT s.ID FROM Sites s JOIN m ON s.MergedIntoID = m.ID) ";
        // Badge doses (Q45): a merge puts the doses of one site under the site that stays, so only an administrator merges sites that hold doses or rights. The words name no dose.
        if (Db.ScalarLong(transaction, sites + "SELECT (SELECT COUNT(*) FROM BadgeResults WHERE SiteID IN (SELECT ID FROM m)) + (SELECT COUNT(*) FROM BadgeReaders WHERE SiteID IN (SELECT ID FROM m))", ("$a", siteId), ("$b", otherId)) > 0)
            return "An administrator must merge these sites.";
        return Db.ScalarLong(transaction, $"""
                                           WITH RECURSIVE m(ID) AS (SELECT ID FROM Sites WHERE ID IN ($a, $b) UNION SELECT s.ID FROM Sites s JOIN m ON s.MergedIntoID = m.ID)
                                           SELECT COUNT(*) FROM ClientSites c JOIN Users u ON u.ID = c.UserID
                                           WHERE c.SiteID IN (SELECT ID FROM m) AND u.AccessLevel NOT IN ({AccessLevels.Administrator}, {AccessLevels.Physicist})
                                           """, ("$a", siteId), ("$b", otherId)) > 0
            ? "A client account is assigned to one of these sites, so only an administrator can merge them or undo the merge."
            : null;
    }

    private static MergeSide Side(SqliteTransaction transaction, MergeKind kind, int id)
    {
        var detail = kind == MergeKind.Site
            ? Db.Query(transaction, "SELECT City, State FROM Sites WHERE ID = $id", r => Joined(", ", r.Str(0), r.Str(1)), ("$id", id))[0]
            : Db.Query(transaction, "SELECT u.Make, u.Model, s.SiteName, u.Room FROM Units u LEFT JOIN Sites s ON s.ID = CAST(u.SiteID AS INTEGER) WHERE u.ID = $id",
                r => Joined(" · ", Joined(" ", r.Str(0), r.Str(1)), r.Str(2), r.Str(3) is { Length: > 0 } room ? "Room " + room : null), ("$id", id))[0];
        var signed = Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM TestSessions WHERE SignedDate IS NOT NULL AND UnitID IN ({UnitsOf(kind)})", ("$id", id));
        return new MergeSide(id, NameOf(transaction, kind, id) ?? Entity(kind), detail, Holdings(transaction, kind, id), signed);
    }

    private static string Joined(string separator, params string?[] parts) => string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static string UnitsOf(MergeKind kind) =>
        kind == MergeKind.Unit ? "$id" : "SELECT ID FROM Units WHERE CAST(SiteID AS INTEGER) = $id AND MergedIntoID IS NULL";

    /// <summary>The records that name the site or unit, counted from the same link columns the merge moves; a site's tests too.</summary>
    internal static IReadOnlyList<MergeHolding> Holdings(SqliteTransaction transaction, MergeKind kind, int id)
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        void Add(string label, long count)
        {
            if (count > 0) counts[label] = counts.GetValueOrDefault(label) + count;
        }

        foreach (var link in MergedLinks.Links.Where(l => l.Target == Table(kind) && Db.HasColumn(transaction.Connection!, l.Table, l.Column)))
            Add(MergeLabels.Of(link.Table), Db.ScalarLong(transaction,
                $"SELECT COUNT(*) FROM {link.Table} WHERE CAST({link.Column} AS INTEGER) = $id{(link.Table == "Units" ? " AND MergedIntoID IS NULL" : "")}", ("$id", id)));
        if (kind == MergeKind.Site)
            Add(MergeLabels.Of("TestSessions"), Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM TestSessions WHERE UnitID IN ({UnitsOf(kind)})", ("$id", id)));
        return counts.Select(c => new MergeHolding(c.Key, c.Value)).OrderBy(h => MergeLabels.Order(h.Label)).ThenBy(h => h.Label, StringComparer.CurrentCulture).ToList();
    }

    private static List<MergeDifference> Differences(SqliteTransaction transaction, MergeKind kind, int keptId, int otherId)
    {
        var kept = Row(transaction, Table(kind), "ID", keptId)!;
        var other = Row(transaction, Table(kind), "ID", otherId)!;
        var result = new List<MergeDifference>();
        foreach (var field in Fields(kind))
        {
            var a = kept.GetValueOrDefault(field.Column);
            var b = other.GetValueOrDefault(field.Column);
            if (Same(a, b) || IsBlank(b)) continue;   // a blank value of the duplicate has nothing to offer
            result.Add(new MergeDifference(field.Column, field.Label, Shown(transaction, field.Column, a), Shown(transaction, field.Column, b), field.Both && !IsBlank(a),
                IsBlank(a) ? MergeTake.Other : field.Both ? MergeTake.Both : MergeTake.Kept));
        }

        if (kind == MergeKind.Site)
            foreach (var (card, mine, theirs) in SharedCards(transaction, keptId, otherId))
                result.Add(new MergeDifference(CardKey(card, mine), CardLabel(card, mine), Summary(card, mine), Summary(card, theirs), false, MergeTake.Kept));
        return result;
    }

    private static IReadOnlyList<string> Warnings(SqliteTransaction transaction, MergeKind kind, int keptId, int otherId, MergeSide other)
    {
        var list = new List<string>();
        if (other.SignedTests > 0)
            list.Add(other.SignedTests == 1
                ? $"1 signed test of {other.Name} keeps its signature and content. Its report still names the {Word(kind)} it was signed for."
                : $"{other.SignedTests.Plural("signed test")} of {other.Name} keep their signature and content. Their reports still name the {Word(kind)} they were signed for.");
        if (kind == MergeKind.Site)
        {
            var accounts = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM (SELECT UserID FROM ClientSites WHERE SiteID IN ($a, $b) GROUP BY UserID HAVING COUNT(DISTINCT SiteID) = 1)",
                ("$a", keptId), ("$b", otherId));
            if (accounts > 0)
                list.Add($"{accounts.Plural("client account")} can see only one of these sites now. After the merge the account sees the units and reports of both.");
            // Badge doses (Q45) move under the site that stays: those who may read that site then read these too. An administrator is told who, by name.
            if (GlobalConfig.currentUser is { IsAdministrator: true } && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM BadgeResults WHERE SiteID = $b", ("$b", otherId)) > 0)
            {
                var readers = Db.Query(transaction, "SELECT u.FirstName, u.LastName, u.Username FROM BadgeReaders r JOIN Users u ON u.ID = r.UserID WHERE r.SiteID = $a AND r.UserID NOT IN (SELECT UserID FROM BadgeReaders WHERE SiteID = $b) ORDER BY u.LastName, u.FirstName", r => Olympus.Sync.Contracts.ClientWrites.DisplayName(r.Str(0), r.Str(1), r.Str(2)), ("$a", keptId), ("$b", otherId));
                if (readers.Count > 0) list.Add($"After the merge, {string.Join(", ", readers)} can also read the badge doses of {other.Name}.");
            }
        }

        return list;
    }

    // ------------------------------------------------------------------ merge

    /// <summary>
    /// Merges <paramref name="otherId"/> into <paramref name="keptId"/> in one transaction. <paramref name="take"/> gives, by
    /// <see cref="MergeDifference.Key"/>, whose value the kept record has; a key left out keeps the kept record's.
    /// </summary>
    public static void Merge(MergeKind kind, int keptId, int otherId, IReadOnlyDictionary<string, MergeTake> take)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        EnsureMergeable(transaction, kind, keptId, otherId);
        var table = Table(kind);
        var kept = Row(transaction, table, "ID", keptId)!;
        var other = Row(transaction, table, "ID", otherId)!;
        var (keptName, otherName) = (NameOf(transaction, kind, keptId), NameOf(transaction, kind, otherId));

        var changes = new List<FieldChange>();
        foreach (var field in Fields(kind))
        {
            if (take.GetValueOrDefault(field.Column) is var choice && choice == MergeTake.Kept) continue;
            var before = kept.GetValueOrDefault(field.Column);
            var after = other.GetValueOrDefault(field.Column);
            if (choice == MergeTake.Both && !IsBlank(before) && !IsBlank(after)) after = $"{before}\n{after}";
            if (!Same(before, after)) changes.Add(new FieldChange(field, before, after));
        }

        var cards = kind == MergeKind.Site
            ? SharedCards(transaction, keptId, otherId).Where(c => take.GetValueOrDefault(CardKey(c.Card, c.Mine)) == MergeTake.Other).ToList()
            : [];

        // The duplicate first: it gives up its name or serial number before the kept record may take it (here and on the sync service).
        Db.Execute(transaction, $"UPDATE {table} SET MergedIntoID = $k, MergedDate = $at, MergedBy = $by, MergedValues = $v WHERE ID = $id",
            ("$k", keptId), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$by", AuditTrail.CurrentUserName),
            ("$v", Remembered(transaction, changes, cards).ToJsonString()), ("$id", otherId));
        AuditTrail.Record(transaction, Entity(kind), Text(otherId), AuditTrail.Changed, MergedIntoField, null, keptName);
        AuditTrail.Record(transaction, Entity(kind), Text(keptId), AuditTrail.Changed, MergedFromField, null, otherName);

        SetFields(transaction, kind, keptId, changes);
        foreach (var (card, mine, theirs) in cards) SetCard(transaction, card, keptId, mine, theirs);
        Settle(transaction);
        // A duplicate the sync service refused is settled by the merge: both are sent again, and the conflict goes from the list.
        Db.Execute(transaction, $"UPDATE SyncOutbox SET State = 'Pending', BlockReason = NULL WHERE TableName = '{table}' AND State = 'Blocked' AND BlockReason = 'duplicate' AND RowUid IN ($a, $b)",
            ("$a", kept["Uid"]), ("$b", other["Uid"]));
        Db.Execute(transaction, $"UPDATE SyncConflicts SET Dismissed = 1 WHERE TableName = '{table}' AND Reason = 'duplicate' AND RowUid IN ($a, $b)", ("$a", kept["Uid"]), ("$b", other["Uid"]));
        transaction.Commit();
    }

    private static int? SiteOf(SqliteTransaction transaction, int unitId) =>
        Db.Query(transaction, "SELECT CAST(SiteID AS INTEGER) FROM Units WHERE ID = $id", r => r.Int(0), ("$id", unitId)).FirstOrDefault();

    /// <summary>
    /// Units merged into a unit that is at another site now go to that site too (D361), so the client accounts there get the row that its
    /// earlier tests name. The caller's transaction tracks the change: it is sent.
    /// </summary>
    internal static void MoveMergedUnits(SqliteTransaction transaction)
    {
        foreach (var (id, uid, site) in Db.Query(transaction, "SELECT ID, Uid, CAST(SiteID AS INTEGER) FROM Units WHERE MergedIntoID IS NOT NULL",
                     r => (r.GetInt32(0), r.Str(1), r.Int(2))))
        {
            var kept = MergedLinks.Resolve(transaction, "Units", id);
            if (kept == id || SiteOf(transaction, kept) is not { } now || now == site) continue;
            Db.Execute(transaction, "UPDATE Units SET SiteID = $s WHERE ID = $id", ("$s", now), ("$id", id));
            if (uid is not null) MergedLinks.Forget(transaction, "Units", uid, ["SiteID"]);
            AuditTrail.RecordChanges(transaction, "Unit", Text(id), [("Site", NameOf(transaction, MergeKind.Site, site ?? 0), NameOf(transaction, MergeKind.Site, now))]);
        }
    }

    private static void Settle(SqliteTransaction transaction)
    {
        foreach (var unit in MergedLinks.SettleUntracked(transaction)) TestManager.UpdateUnitStatus(transaction, unit);
    }

    /// <summary>Puts every link where the merges on this computer say; nothing to do (and nothing read but two counts) without a merge.</summary>
    public static void SettleAll()
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (!MergedLinks.Any(transaction)) return;
        Settle(transaction);
        transaction.Commit();
    }

    private static void SetFields(SqliteTransaction transaction, MergeKind kind, int id, IReadOnlyList<FieldChange> changes)
    {
        if (changes.Count == 0) return;
        Db.Execute(transaction, $"UPDATE {Table(kind)} SET {string.Join(", ", changes.Select((c, i) => $"{c.Field.Column} = $v{i}"))} WHERE ID = $id",
            changes.Select((c, i) => ($"$v{i}", c.After)).Append(("$id", id)).ToArray());
        AuditTrail.RecordChanges(transaction, Entity(kind), Text(id),
            changes.Select(c => (c.Field.AuditName ?? c.Field.Column, Shown(transaction, c.Field.Column, c.Before), Shown(transaction, c.Field.Column, c.After))).ToList());
        if (kind == MergeKind.Unit && changes.FirstOrDefault(c => c.Field.Column == "SiteID") is { After: { } site })
        {
            ClinicalProtocols.MoveUnitToSite(transaction, id, Convert.ToInt32(site, CultureInfo.InvariantCulture));
            FloorMaps.FloorMapManager.DeleteForUnit(transaction, id);   // as a unit edit does: the old site's floor map no longer holds it
        }
    }

    private static void SetCard(SqliteTransaction transaction, Card card, int siteId, Dictionary<string, object?> mine, IReadOnlyDictionary<string, object?> values)
    {
        Db.Execute(transaction, $"UPDATE {card.Table} SET {string.Join(", ", card.Values.Select((c, i) => $"{c} = $v{i}"))} WHERE Uid = $u",
            card.Values.Select((c, i) => ($"$v{i}", values.GetValueOrDefault(c))).Append(("$u", mine["Uid"])).ToArray());
        AuditTrail.RecordChanges(transaction, "Site", Text(siteId), [(CardLabel(card, mine), Summary(card, mine), Summary(card, values))]);
    }

    // ------------------------------------------------------------------ undo

    /// <summary>The duplicates merged into a record, newest first.</summary>
    public static List<MergedRecord> MergedInto(MergeKind kind, int keptId)
    {
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        return Db.Query(transaction, $"SELECT ID, MergedDate, MergedBy FROM {Table(kind)} WHERE MergedIntoID = $id ORDER BY MergedDate DESC, ID DESC",
                r => (Id: r.GetInt32(0), Date: r.Date(1), By: r.Str(2)), ("$id", keptId))
            .Select(m => new MergedRecord(kind, m.Id, NameOf(transaction, kind, m.Id) ?? Entity(kind), m.Date, m.By)).ToList();
    }

    /// <summary>Why the merge of this duplicate can't be undone, or null when it can.</summary>
    public static string? UndoRefusal(MergeKind kind, int mergedId)
    {
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        return UndoRefusal(transaction, kind, mergedId);
    }

    private static string? UndoRefusal(SqliteTransaction transaction, MergeKind kind, int mergedId)
    {
        var table = Table(kind);
        var kept = Db.Query(transaction, $"SELECT k.ID, k.MergedIntoID FROM {table} m JOIN {table} k ON k.ID = m.MergedIntoID WHERE m.ID = $id",
            r => (Id: r.GetInt32(0), Merged: r.Int(1)), ("$id", mergedId));
        if (kept.Count == 0) return "This record is not merged.";
        if (kept[0].Merged is not null) return $"{NameOf(transaction, kind, kept[0].Id)} was merged into another {Word(kind)} since. Undo that merge first.";
        return kind == MergeKind.Unit ? null : ClientRefusal(transaction, kept[0].Id, mergedId) ?? UnitsAcross(transaction, mergedId);
    }

    /// <summary>A unit of the duplicate site that is merged with a unit of the other one: apart, each site would show the other's tests.</summary>
    private static string? UnitsAcross(SqliteTransaction transaction, int mergedSiteId)
    {
        string AtIt(string unit) => $"({RecordedPlaces.NamedUid("Units", unit, "SiteID", "Sites")} IN (SELECT s.Uid FROM Sites s WHERE s.ID IN (SELECT ID FROM d)))";
        var across = Db.Query(transaction, $"""
                                            WITH RECURSIVE d(ID) AS (SELECT $id UNION SELECT s.ID FROM Sites s JOIN d ON s.MergedIntoID = d.ID)
                                            SELECT u.ID FROM Units u JOIN Units k ON k.ID = u.MergedIntoID WHERE {AtIt("u")} <> {AtIt("k")} LIMIT 1
                                            """, r => r.GetInt32(0), ("$id", mergedSiteId));
        return across.Count == 0 ? null : $"A unit of one site is merged into a unit of the other one. Undo the merge of {NameOf(transaction, MergeKind.Unit, across[0])} first.";
    }

    /// <summary>The site to use where a setting on this computer names one: the site it was merged into, or itself.</summary>
    public static int? KeptSite(int? siteId)
    {
        if (siteId is not { } id) return null;
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        return MergedLinks.Resolve(transaction, "Sites", id);
    }

    /// <summary>The tests started under the kept record after the merge: they name it, so they stay there on Undo. 0 for none.</summary>
    public static int TestsSinceMerge(MergeKind kind, int mergedId)
    {
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        var row = Db.Query(transaction, $"SELECT MergedIntoID, MergedDate FROM {Table(kind)} WHERE ID = $id", r => (Kept: r.Int(0), At: r.Date(1)), ("$id", mergedId)).FirstOrDefault();
        if (row.Kept is not { } kept || row.At is not { } at) return 0;
        return Db.Query(transaction, $"""
                                       SELECT s.CreatedDate FROM TestSessions s WHERE s.UnitID IN ({UnitsOf(kind)})
                                         AND NOT EXISTS (SELECT 1 FROM SyncMergedLinks l WHERE l.RowUid = s.Uid)
                                       """, r => r.Date(0), ("$id", kept))
            .Count(created => created is { } c && c.ToUniversalTime() > at.ToUniversalTime());
    }

    /// <summary>
    /// Undoes the merge of a duplicate in one transaction: every record goes back to the one it names, the kept record gets the
    /// values it had (where nobody changed them since), and the duplicate is a record of its own again.
    /// </summary>
    public static void Undo(MergeKind kind, int mergedId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (UndoRefusal(transaction, kind, mergedId) is { } refusal) throw new InvalidOperationException(refusal);
        var table = Table(kind);
        var (keptId, stored, uid) = Db.Query(transaction, $"SELECT MergedIntoID, MergedValues, Uid FROM {table} WHERE ID = $id", r => (r.GetInt32(0), r.Str(1), r.Str(2)), ("$id", mergedId))[0];
        var (keptName, otherName) = (NameOf(transaction, kind, keptId), NameOf(transaction, kind, mergedId));

        // The kept record first: it gives the duplicate's name or serial number back.
        PutValuesBack(transaction, kind, keptId, Parse(stored));
        Db.Execute(transaction, $"UPDATE {table} SET MergedIntoID = NULL, MergedDate = NULL, MergedBy = NULL, MergedValues = NULL WHERE ID = $id", ("$id", mergedId));
        AuditTrail.Record(transaction, Entity(kind), Text(mergedId), AuditTrail.Changed, MergedIntoField, keptName, null);
        AuditTrail.Record(transaction, Entity(kind), Text(keptId), AuditTrail.Changed, MergedFromField, otherName, null);
        Settle(transaction);
        if (kind == MergeKind.Unit && SiteOf(transaction, mergedId) is { } site
            && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ClinicalProtocols WHERE UnitID = $u AND SiteID <> $s", ("$u", mergedId), ("$s", site)) > 0)
            ClinicalProtocols.MoveUnitToSite(transaction, mergedId, site);
        // Sent after the kept record, so the service takes the name or serial number back from that one first.
        Db.Execute(transaction, $"UPDATE SyncOutbox SET ChangedAt = strftime('%Y-%m-%dT%H:%M:%fZ', ChangedAt, '+0.01 seconds') WHERE TableName = '{table}' AND RowUid = $u", ("$u", uid));
        transaction.Commit();
    }

    /// <summary>The values of a merge on the kept record, for one the sync service refused: as before it, or <paramref name="again"/> as the merge set them.</summary>
    internal static void PutValues(SqliteTransaction transaction, MergeKind kind, string keptUid, string? mergedValues, bool again)
    {
        if (Db.Query(transaction, $"SELECT ID FROM {Table(kind)} WHERE Uid = $u", r => r.Int(0), ("$u", keptUid)).FirstOrDefault() is { } id)
            PutValuesBack(transaction, kind, id, Parse(mergedValues), again);
    }

    /// <summary>The duplicate is a record of its own again; only for one the sync service never held, whose merge it refused.</summary>
    internal static void Separate(SqliteTransaction transaction, MergeKind kind, string uid) =>
        Db.Execute(transaction, $"UPDATE {Table(kind)} SET MergedIntoID = NULL, MergedDate = NULL, MergedBy = NULL, MergedValues = NULL WHERE Uid = $u", ("$u", uid));

    private static void PutValuesBack(SqliteTransaction transaction, MergeKind kind, int keptId, JsonObject? values, bool again = false)
    {
        var (to, from) = again ? (1, 0) : (0, 1);
        var now = Row(transaction, Table(kind), "ID", keptId)!;
        var changes = new List<FieldChange>();
        foreach (var field in Fields(kind))
        {
            if (values?["fields"]?[field.Column] is not JsonArray { Count: 2 } pair) continue;
            var current = now.GetValueOrDefault(field.Column);
            var before = Restored(transaction, field.Column, pair[to]);
            if (Same(current, Restored(transaction, field.Column, pair[from])) && !Same(current, before)) changes.Add(new FieldChange(field, current, before));
        }

        SetFields(transaction, kind, keptId, changes);
        foreach (var entry in (values?["cards"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (SiteCards.FirstOrDefault(c => c.Table == entry["table"]?.GetValue<string>()) is not { } card
                || entry[again ? "after" : "before"] is not JsonObject before || entry[again ? "before" : "after"] is not JsonObject after
                || Row(transaction, card.Table, "Uid", entry["uid"]?.GetValue<string>()) is not { } mine) continue;
            if (card.Values.All(v => Same(mine.GetValueOrDefault(v), Value(after[v])))) SetCard(transaction, card, keptId, mine, card.Values.ToDictionary(v => v, v => Value(before[v])));
        }
    }
}
