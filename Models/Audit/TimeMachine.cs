using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Audit;

/// <summary>
/// One line of the time machine (B4.12): a label and what it was on the chosen day. <see cref="Known"/> false means the record cannot say
/// (shown as "Unknown", never guessed); <see cref="Now"/> is today's value when it differs, so the change since shows.
/// </summary>
public sealed record AsOfLine(string Label, string? Value, bool Known = true, string? Now = null, string? Note = null)
{
    public string ValueText => !Known ? "Unknown" : string.IsNullOrWhiteSpace(Value) ? "(blank)" : Value!;

    /// <summary>True when the value then is known and differs from today's.</summary>
    public bool ChangedSince => Known && Now is not null && !string.Equals((Value ?? "").Trim(), Now.Trim(), StringComparison.Ordinal);

    /// <summary>"Now: VA50", or the note; empty when neither applies.</summary>
    public string Hint => ChangedSince ? $"Now: {(string.IsNullOrWhiteSpace(Now) ? "(blank)" : Now)}" + (Note is null ? "" : " · " + Note) : Note ?? string.Empty;

    public bool HasHint => Hint.Length > 0;
    public bool IsUnknown => !Known;
}

/// <summary>A section of the time machine: its title, its lines, and what it says when it has none.</summary>
public sealed record AsOfSection(string Title, IReadOnlyList<AsOfLine> Lines, string EmptyText)
{
    public bool IsEmpty => Lines.Count == 0;
}

/// <summary>A field of a record whose history the audit trail keeps: its audit field name, its label and today's value as the audit trail writes it.</summary>
public sealed record AuditedField(string Field, string Label, string? Now);

/// <summary>
/// The time machine's rules (B4.12, glossary: time machine), pure: a record as it stood at the end of a chosen day, rebuilt backwards from
/// today's values through the audit trail. A field's value then is the old value of its first change after the day; with no change after
/// it, today's value, but only when the audit trail already ran on that day (otherwise it is unknown). Nothing is guessed.
/// </summary>
public static class TimeMachine
{
    /// <summary>The end of the chosen (local) day, in UTC, which the audit trail is compared in.</summary>
    public static DateTime EndUtc(DateTime day) => DateTime.SpecifyKind(day.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();

    /// <summary>An audit entry's time in UTC (the trail stores UTC; a local time is converted).</summary>
    public static DateTime Utc(DateTime at) => at.Kind == DateTimeKind.Local ? at.ToUniversalTime() : DateTime.SpecifyKind(at, DateTimeKind.Utc);

    /// <summary>The value of one field at <paramref name="endUtc"/>. <paramref name="auditSinceUtc"/> is when the audit trail began (its oldest row).</summary>
    public static AsOfLine Field(AuditedField field, IEnumerable<AuditEntry> entries, DateTime endUtc, DateTime? auditSinceUtc)
    {
        var next = entries.Where(e => e.Action == AuditTrail.Changed && string.Equals(e.Field, field.Field, StringComparison.Ordinal) && Utc(e.At) >= endUtc)
            .OrderBy(e => Utc(e.At)).ThenBy(e => e.Id).FirstOrDefault();
        if (next is not null) return new AsOfLine(field.Label, next.OldValue, true, field.Now ?? string.Empty);
        var known = auditSinceUtc is { } since && since < endUtc;
        return new AsOfLine(field.Label, field.Now, known);
    }

    /// <summary>Every field at <paramref name="endUtc"/>.</summary>
    public static IReadOnlyList<AsOfLine> Fields(IEnumerable<AuditedField> fields, IReadOnlyList<AuditEntry> entries, DateTime endUtc, DateTime? auditSinceUtc) =>
        fields.Select(f => Field(f, entries, endUtc, auditSinceUtc)).ToList();

    /// <summary>
    /// Whether the record existed at <paramref name="endUtc"/>: true or false from its Created entry; without one, true when it was
    /// <paramref name="knownFrom"/> (an install or first test date) by then, else null (unknown).
    /// </summary>
    public static bool? Existed(IEnumerable<AuditEntry> entries, DateTime endUtc, DateTime? knownFrom = null)
    {
        var created = entries.Where(e => e.Action == AuditTrail.Created).Select(e => Utc(e.At)).DefaultIfEmpty(DateTime.MaxValue).Min();
        if (created != DateTime.MaxValue) return created < endUtc;
        return knownFrom is { } from && EndUtc(from) <= endUtc ? true : null;
    }

    /// <summary>The value of a setting kept in the audit trail (such as the practice default release) at <paramref name="endUtc"/>.</summary>
    public static AsOfLine Setting(string label, string entity, string field, string? now, IEnumerable<AuditEntry> entries, DateTime endUtc, DateTime? auditSinceUtc) =>
        Field(new AuditedField(field, label, now), entries.Where(e => e.Entity == entity), endUtc, auditSinceUtc);

    /// <summary>"2026-03-01".</summary>
    public static string Day(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
