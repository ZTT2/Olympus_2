using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Audit;

/// <summary>A record whose changes a <see cref="ChangeFeed"/> reads: its audit entity and id ("Unit", "12").</summary>
public sealed record ChangeFeedRecord(string Entity, string EntityId, string Label);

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
            var rows = Db.Query("""
                                SELECT At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue
                                FROM AuditLog WHERE ($e = '' OR Entity = $e) AND At >= $from AND At < $until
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

    /// <summary>"Room: 3 → 4", "Created", "Deleted: Unit".</summary>
    public static string Describe(string action, string? field, string? oldValue, string? newValue) =>
        field is null ? action
        : action == AuditTrail.Changed ? $"{field}: {oldValue ?? "(blank)"} → {newValue ?? "(blank)"}"
        : $"{action}: {field}{(newValue is null ? string.Empty : " " + newValue)}";
}
