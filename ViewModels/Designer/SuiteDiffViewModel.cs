using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Lucide.Avalonia;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One line of a diff dialog: a heading and its detail text (also used by the report template diff).</summary>
public sealed record DiffLine(string Heading, string Detail);

/// <summary>One row of the suite version diff: an icon and a plain sentence.</summary>
public sealed record DiffRow(string Text, LucideIconKind Icon);

/// <summary>A heading of the suite version diff (Added, Removed, Changed or Moved) with its rows.</summary>
public sealed record DiffGroup(string Heading, LucideIconKind Icon, IReadOnlyList<DiffRow> Rows)
{
    /// <summary>The number of rows, shown next to the heading.</summary>
    public int Count => Rows.Count;
}

/// <summary>The diff view: what differs between two suite versions of one test suite (spec section 7), grouped and in plain sentences.</summary>
public sealed class SuiteDiffViewModel : ViewModelBase
{
    /// <summary>Compares two suite versions' definitions; the titles name them.</summary>
    public SuiteDiffViewModel(string leftTitle, SuiteDefinition left, string rightTitle, SuiteDefinition right)
    {
        Title = $"{leftTitle} to {rightTitle}";
        Result = SuiteDiff.Compare(left, right);
        Summary = Result.Summary();

        var added = new List<DiffRow>();
        var removed = new List<DiffRow>();
        var changed = new List<DiffRow>();
        var moved = new List<DiffRow>();

        foreach (var h in Result.HeaderChanges)
            Route(FieldSentence("Header", h.Path, h.Old, h.New), h, added, removed, changed, moved);
        foreach (var p in Result.PageChanges ?? Array.Empty<FieldChange>())
            Route(PageSentence(p, null), p, added, removed, changed, moved);
        foreach (var t in Result.Added) added.Add(new DiffRow($"Test '{t.Name}' added to {SectionText(t.Section)}", LucideIconKind.Plus));
        foreach (var t in Result.Removed) removed.Add(new DiffRow($"Test '{t.Name}' removed from {SectionText(t.Section)}", LucideIconKind.Minus));
        foreach (var t in Result.Changed)
        {
            foreach (var f in t.FieldChanges)
            {
                if (f.Path == "position")
                    moved.Add(new DiffRow($"'{t.Name}' moved from position {f.Old} to {f.New}", LucideIconKind.ArrowUpDown));
                else if (f.Path == "id")
                    changed.Add(new DiffRow($"'{t.Name}' renamed from {f.Old} to {f.New}", LucideIconKind.Pencil));
                else
                    changed.Add(new DiffRow(SuiteDiffResult.DescribeStepChange(f) is { } step ? $"'{t.Name}': {step}" : FieldSentence($"'{t.Name}'", f.Path, f.Old, f.New), LucideIconKind.Pencil));
            }
        }
        foreach (var o in Result.OverrideChanges)
        {
            var who = "Override layer '" + (string.IsNullOrWhiteSpace(o.Model) ? o.Make : o.Make + " " + o.Model) + "'";
            switch (o.Kind)
            {
                case "added": added.Add(new DiffRow($"{who} added", LucideIconKind.Plus)); break;
                case "removed": removed.Add(new DiffRow($"{who} removed", LucideIconKind.Minus)); break;
                default:
                    foreach (var f in o.Changes)
                        Route(f.Path.StartsWith("ops[page:", StringComparison.Ordinal) || f.Path.StartsWith("pages[", StringComparison.Ordinal)
                            ? PageSentence(f, who) : FieldSentence(who, f.Path, f.Old, f.New), f, added, removed, changed, moved);
                    break;
            }
        }
        if (Result.FormattingOnlyCount > 0)
            changed.Add(new DiffRow($"{Result.FormattingOnlyCount} formula or limit edit(s) changed spacing only and are not counted", LucideIconKind.Info));

        var groups = new List<DiffGroup>();
        if (added.Count > 0) groups.Add(new DiffGroup("Added", LucideIconKind.Plus, added));
        if (removed.Count > 0) groups.Add(new DiffGroup("Removed", LucideIconKind.Minus, removed));
        if (changed.Count > 0) groups.Add(new DiffGroup("Changed", LucideIconKind.Pencil, changed));
        if (moved.Count > 0) groups.Add(new DiffGroup("Moved", LucideIconKind.ArrowUpDown, moved));
        Groups = groups;
    }

    private static void Route(string text, FieldChange f, List<DiffRow> added, List<DiffRow> removed, List<DiffRow> changed, List<DiffRow> moved)
    {
        if (f.Path.EndsWith(".position", StringComparison.Ordinal)) moved.Add(new DiffRow(text, LucideIconKind.ArrowUpDown));
        else if (f.Old is null && f.New is not null && f.Path.EndsWith(']')) added.Add(new DiffRow(text, LucideIconKind.Plus));
        else if (f.New is null && f.Old is not null && f.Path.EndsWith(']')) removed.Add(new DiffRow(text, LucideIconKind.Minus));
        else changed.Add(new DiffRow(text, LucideIconKind.Pencil));
    }

    private static string SectionText(string section) => string.IsNullOrWhiteSpace(section) ? "the suite" : $"'{section}'";

    private static string Value(string? v)
    {
        if (v is null) return "(none)";
        var t = v.Trim();
        return t.Length > 60 ? "'" + t[..57] + "...'" : "'" + t + "'";
    }

    private static bool IsPlain(string? v) => v is null || !(v.TrimStart().StartsWith('{') || v.TrimStart().StartsWith('['));

    /// <summary>"Subject: field changed from 'a' to 'b'" (or set to / cleared); long or structured values are left out.</summary>
    private static string FieldSentence(string subject, string path, string? old, string? now)
    {
        var field = path.Replace(".", " ");
        if (old is null && now is null) return $"{subject}: {field} changed";
        if (!IsPlain(old) || !IsPlain(now)) return old is null ? $"{subject}: {field} added" : now is null ? $"{subject}: {field} removed" : $"{subject}: {field} changed";
        if (old is null) return $"{subject}: {field} set to {Value(now)}";
        if (now is null) return $"{subject}: {field} cleared (was {Value(old)})";
        return $"{subject}: {field} changed from {Value(old)} to {Value(now)}";
    }

    private static readonly Dictionary<string, string> Kinds = new(StringComparer.Ordinal)
    {
        ["pages"] = "Input page", ["tables"] = "table", ["columns"] = "column", ["cells"] = "cell",
        ["items"] = "item", ["statColumns"] = "stat column",
    };

    private static readonly Regex Segment = new(@"(?<name>\w+)\[(?<id>[^\]]*)\]|\.(?<field>\w+)", RegexOptions.Compiled);

    /// <summary>A plain sentence for a change under <c>pages[...]</c> (or an override layer's <c>ops[page:...]</c>).</summary>
    private static string PageSentence(FieldChange c, string? prefix)
    {
        var isOp = c.Path.StartsWith("ops[", StringComparison.Ordinal);
        var path = c.Path.Replace("ops[page:", "pages[").Replace(".set.", ".");
        var places = new List<(string Kind, string Id)>();
        var fields = new List<string>();
        foreach (Match m in Segment.Matches(path))
        {
            if (m.Groups["field"].Success) fields.Add(m.Groups["field"].Value);
            else places.Add((Kinds.TryGetValue(m.Groups["name"].Value, out var k) ? k : m.Groups["name"].Value, m.Groups["id"].Value));
        }
        var lead = prefix is null ? string.Empty : prefix + ": ";
        static string Where(IEnumerable<(string Kind, string Id)> p) => string.Join(" in ", p.Select(x => $"{x.Kind} '{x.Id}'"));
        if (fields.Count == 0 && places.Count > 0)
        {
            var last = places[^1];
            var parent = places.Count > 1 ? " in " + Where(places.Take(places.Count - 1).Reverse()) : string.Empty;
            var what = isOp ? c.New ?? c.Old ?? "changed" : c.Old is null ? "added" : c.New is null ? "removed" : "changed";
            return $"{lead}{last.Kind} '{last.Id}'{parent} {what}";
        }
        var subject = places.Count == 0 ? "Pages" : Where(places.AsEnumerable().Reverse());
        var field = string.Join(" ", fields);
        if (field == "position") return $"{lead}{subject} moved from position {c.Old} to {c.New}";
        return FieldSentence(lead + subject, field, c.Old, c.New);
    }

    /// <summary>The heading, such as "Version 2 to Version 3".</summary>
    public string Title { get; }

    /// <summary>The structured diff.</summary>
    public SuiteDiffResult Result { get; }

    /// <summary>The one-line summary, such as "2 added, 1 removed".</summary>
    public string Summary { get; }

    /// <summary>The rows under the headings Added, Removed, Changed and Moved; a heading with no rows is left out.</summary>
    public IReadOnlyList<DiffGroup> Groups { get; }

    /// <summary>True when there are no differences to list.</summary>
    public bool IsEmpty => Result.IsEmpty;
}
