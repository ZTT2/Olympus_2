using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// A client account's modalities (Q77): an administrator may limit a contact to some modalities at its sites. The sync service enforces the
/// limit (a limited account's computer never gets the other units); the checks here serve a computer that the contact shares with staff, and
/// the preview of a client account.
/// </summary>
public static partial class ClientAccess
{
    /// <summary>The modalities an account is limited to, or null for no limit (staff, trainees, and a client without one).</summary>
    public static ClientArea? AreaOf(User? user) => IsClient(user) ? ClientArea.Parse(user!.ClientModalities) : null;

    /// <summary>True when the account may see a unit of this modality.</summary>
    public static bool InArea(User? user, string? modality) => AreaOf(user) is not { } area || area.Includes(modality);

    /// <summary>The records of the area of an account, or null when it has no limit.</summary>
    public static ClientAreaRows? AreaRowsOf(User? user) => AreaOf(user) is { } area ? new ClientAreaRows(area, user!.UserId) : null;

    /// <summary>"CT, MRI" or "Every modality" (the Admin page and the preview).</summary>
    public static string AreaText(User user) => ClientArea.Parse(user.ClientModalities) switch
    {
        null => EveryModality,
        { Modalities.Count: 0 } => "No modality",
        { } area => string.Join(", ", ModalityNames.All.Where(area.Modalities.Contains))
    };

    public const string EveryModality = "Every modality";

    public const string OtherModalityMessage = "Your account is limited to some modalities, and this unit is not one of them.";

    /// <summary>
    /// The guard of a client write about a unit (Q77): the unit's modality must be one the account may see, read in the transaction. The service
    /// checks it again.
    /// </summary>
    internal static void EnsureInArea(SqliteTransaction transaction, User user, int? unitId)
    {
        if (unitId is null || AreaOf(user) is not { } area) return;
        var modality = Db.Query(transaction, "SELECT Modality FROM Units WHERE ID = $u", r => r.Str(0), ("$u", MergedLinks.Resolve(transaction, "Units", unitId.Value))).FirstOrDefault();
        if (!area.Includes(modality)) throw new UnauthorizedAccessException(OtherModalityMessage);
    }
}

/// <summary>
/// The rows of this database that are in a client account's area (Q77), by the same rules as the sync service: each table's tie to a unit or a
/// modality comes from <see cref="ClientAreas"/>. Made for one read; a table is judged once, when asked for.
/// </summary>
public sealed class ClientAreaRows(ClientArea area, int? userId)
{
    private readonly Dictionary<string, Dictionary<int, bool>> _judged = new(StringComparer.Ordinal);

    /// <summary>True when the row is in the area. A table that no rule covers, and a row that is not here, are not.</summary>
    public bool Shows(SqliteConnection connection, string table, int? id) =>
        ClientAreas.Open.ContainsKey(table) || (id is { } row && Judged(connection, table)?.GetValueOrDefault(row) == true);

    private Dictionary<int, bool>? Judged(SqliteConnection connection, string table)
    {
        if (_judged.TryGetValue(table, out var known)) return known;
        if (ClientAreas.TieOf(table) is not { } tie || !Db.TableExists(connection, table)) return null;
        var result = _judged[table] = new Dictionary<int, bool>();
        var links = (tie.UnitLink is { } unit ? [(Name: unit, Target: "Units")] : tie.Links.Select(l => (l.Name, Target: l.Target!)))
            .Where(l => Db.HasColumn(connection, table, l.Name)).ToList();
        var modality = tie.ModalityColumn is { } m && Db.HasColumn(connection, table, m) ? m : "NULL";
        var own = tie.OwnColumn is { } o && Db.HasColumn(connection, table, o) ? o : "NULL";
        var targets = links.Select(l => Judged(connection, l.Target)).ToList();
        var children = tie.ChildUnits.Where(c => Db.TableExists(connection, c.Child))
            .SelectMany(c => Db.Query(connection, $"SELECT CAST({SyncSchema.Find(c.Child)!.ParentColumn} AS INTEGER), CAST({c.Column} AS INTEGER) FROM {c.Child}",
                r => (Parent: r.Int(0) ?? 0, Unit: r.Int(1))))
            .ToLookup(c => c.Parent, c => c.Unit);
        var units = tie.ChildUnits.Count > 0 || tie.AnyUnit ? Judged(connection, "Units") : null;

        var columns = string.Concat(links.Select(l => $", CAST({l.Name} AS INTEGER)"));
        foreach (var row in Db.Query(connection, $"SELECT ID, {modality}, CAST({own} AS INTEGER){columns} FROM {table}",
                     r => (Id: r.Int(0) ?? 0, Modality: r.Str(1), Own: r.Int(2), Links: links.Select((_, i) => r.Int(3 + i)).ToArray())))
            result[row.Id] = Shows(tie, row.Modality, row.Own, row.Links, links, targets, children[row.Id], units);
        if (table == "Units") FollowMerges(connection, result);
        return result;
    }

    /// <summary>A unit that was merged into another (Q72) is in the area of the unit that stays, as on the service.</summary>
    private static void FollowMerges(SqliteConnection connection, Dictionary<int, bool> units)
    {
        if (!Db.HasColumn(connection, "Units", MergedLinks.MergedColumn)) return;
        var merged = Db.Query(connection, $"SELECT ID, {MergedLinks.MergedColumn} FROM Units WHERE {MergedLinks.MergedColumn} IS NOT NULL", r => (Id: r.GetInt32(0), Kept: r.GetInt32(1)))
            .ToDictionary(r => r.Id, r => r.Kept);
        foreach (var id in merged.Keys)
        {
            var at = id;
            for (var i = 0; i < 64 && merged.TryGetValue(at, out var next) && units.ContainsKey(next); i++) at = next;
            units[id] = units.GetValueOrDefault(at);
        }
    }

    /// <summary>The rule of one row: the service's <c>ClientAreaFilter.Shows</c> over local IDs.</summary>
    private bool Shows(AreaTie tie, string? modality, int? own, int?[] linked, IReadOnlyList<(string Name, string Target)> links,
        IReadOnlyList<Dictionary<int, bool>?> targets, IEnumerable<int?> children, Dictionary<int, bool>? units)
    {
        if (tie.UnitLink is not null) return linked is [{ } only] && targets[0]?.GetValueOrDefault(only) == true;
        var inside = children.OfType<int>().Select(u => units?.GetValueOrDefault(u) == true).ToList();
        if (tie.AnyUnit)
        {
            inside.AddRange(Enumerable.Range(0, links.Count).Where(i => links[i].Target == "Units").Select(i => linked[i]).OfType<int>()
                .Select(u => units?.GetValueOrDefault(u) == true));
            if (inside.Count > 0) inside = [inside.Contains(true)];
        }

        for (var i = 0; i < links.Count; i++)
            if ((!tie.AnyUnit || links[i].Target != "Units") && linked[i] is { } id && targets[i] is { } target && target.TryGetValue(id, out var shown))
                inside.Add(shown);
        if (modality?.Trim() is { Length: > 0 } name && name != ModalityNames.General) inside.Add(area.Includes(name));
        if (inside.Count > 0) return inside.TrueForAll(x => x);
        return tie.ShowWhenNone || (tie.OwnColumn is not null && own is not null && own == userId);
    }
}
