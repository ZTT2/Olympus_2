using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Audit;

/// <summary>A record whose changes a <see cref="ChangeFeed"/> reads: its audit entity and id ("Unit", "12").</summary>
public sealed record ChangeFeedRecord(string Entity, string EntityId, string Label);

/// <summary>One audit entry as written: who did what to which record (its entity kind and local id).</summary>
public sealed record ChangeFeedEntry(DateTime At, string UserName, string Entity, string EntityId, string Action, string? Field, string? OldValue, string? NewValue);

/// <summary>One change for a reader: when, who, which record (its label) and what ("Room: 3 → 4").</summary>
public sealed record ChangeFeedLine(DateTime At, string UserName, string Record, string What)
{
    public string Text => $"{At.ToLocalTime().ToIsoDay()} · {Record} · {What} ({UserName})";
}

/// <summary>
/// What changed in a period, read straight from the audit trail (a small reusable reader: the Site Workspace's visit compare uses
/// it, SWS.06, and the Dashboard's change feed can adopt it). Only reads; newest first; field changes say old → new.
/// </summary>
public static class ChangeFeed
{
    /// <summary>The newest changes to <paramref name="records"/> (every record when null) between the two times (UTC; until null: now).</summary>
    public static IReadOnlyList<ChangeFeedLine> Read(IReadOnlyCollection<ChangeFeedRecord>? records, DateTime fromUtc, DateTime? untilUtc = null,
        int limit = 200)
    {
        if (records is { Count: 0 }) return Array.Empty<ChangeFeedLine>();
        var from = fromUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var until = (untilUtc ?? DateTime.UtcNow.AddMinutes(1)).ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var labels = records?.ToDictionary(r => (r.Entity, r.EntityId), r => r.Label);
        var entities = records?.Select(r => r.Entity).Distinct().ToList();
        var lines = new List<ChangeFeedLine>();
        // One query per entity kind keeps the (Entity, EntityID) index in use; the ids are filtered here.
        foreach (var entity in entities ?? new List<string> { "" })
        {
            var rows = Db.Query($"""
                                SELECT At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue
                                FROM AuditLog WHERE ($e = '' OR Entity = $e) AND At >= $from AND At < $until AND {Money.PriceAccess.AuditFilter()}
                                ORDER BY ID DESC LIMIT $n
                                """, r => (At: r.Date(0) ?? DateTime.MinValue, User: r.Str(1) ?? "", Entity: r.Str(2) ?? "", Id: r.Str(3) ?? "",
                    Action: r.Str(4) ?? "", Field: r.Str(5), Old: r.Str(6), New: r.Str(7)),
                ("$e", entity), ("$from", from), ("$until", until), ("$n", labels is null ? limit : limit * 20));
            foreach (var x in rows)
            {
                string record;
                if (labels is null) record = $"{x.Entity} {x.Id}";
                else if (!labels.TryGetValue((x.Entity, x.Id), out var label)) continue;
                else record = label;
                lines.Add(new ChangeFeedLine(x.At, x.User, record, Describe(x.Action, x.Field, x.Old, x.New)));
            }
        }

        return lines.OrderByDescending(l => l.At).Take(limit).ToList();
    }

    /// <summary>
    /// The raw entries of the given entity kinds between the two times (UTC), newest first (Watch, Q22: the watcher works out which are
    /// about its units and sites). Only reads.
    /// </summary>
    public static IReadOnlyList<ChangeFeedEntry> Entries(IReadOnlyCollection<string> entities, DateTime fromUtc, int limit = 1000)
    {
        var from = fromUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var all = new List<ChangeFeedEntry>();
        foreach (var entity in entities)
            all.AddRange(Db.Query($"""
                                  SELECT At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue
                                  FROM AuditLog WHERE Entity = $e AND At >= $from AND {Money.PriceAccess.AuditFilter()} ORDER BY ID DESC LIMIT $n
                                  """, r => new ChangeFeedEntry(r.Date(0) ?? DateTime.MinValue, r.Str(1) ?? "", r.Str(2) ?? "", r.Str(3) ?? "",
                    r.Str(4) ?? "", r.Str(5), r.Str(6), r.Str(7)), ("$e", entity), ("$from", from), ("$n", limit)));
        return all.OrderByDescending(e => e.At).ToList();
    }

    /// <summary>"Room: 3 → 4", "Created", "Deleted: Unit".</summary>
    public static string Describe(string action, string? field, string? oldValue, string? newValue) =>
        field is null ? action
        : action == AuditTrail.Changed ? $"{field}: {oldValue ?? "(blank)"} → {newValue ?? "(blank)"}"
        : $"{action}: {field}{(newValue is null ? string.Empty : " " + newValue)}";
}
