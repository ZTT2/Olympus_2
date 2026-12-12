using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Reporting;

/// <summary>
/// RPT.18: the template kinds, scopes for documents that are not test reports (glossary: template kind). A template with the
/// scope "Dose report" lays out the dosimetry report PDF; "Annual summary" lays out the annual summary PDF. They are never in a
/// release: only the newest published version of such a template is used, and without one Olympus prints its built-in PDF.
/// </summary>
public static class ReportKinds
{
    public const string DoseReport = "Dose report";
    public const string AnnualSummary = "Annual summary";

    /// <summary>The template kinds, in the order the scope lists show them.</summary>
    public static IReadOnlyList<string> All { get; } = new[] { DoseReport, AnnualSummary };

    /// <summary>Every scope a template can have: "Any", the modalities, then the template kinds.</summary>
    public static IReadOnlyList<string> Scopes { get; } = new[] { "Any" }.Concat(Modalities.All).Concat(All).ToList();

    /// <summary>True when the scope is a template kind (case ignored).</summary>
    public static bool IsKind(string? scope) => Of(scope) is not null;

    /// <summary>The template kind the scope names, or null.</summary>
    public static string? Of(string? scope) =>
        All.FirstOrDefault(k => string.Equals(k, scope?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The token and table name prefix of a kind: "dose." or "annual."; null for other scopes.</summary>
    public static string? PrefixOf(string? scope) => Of(scope) switch
    {
        DoseReport => "dose.",
        AnnualSummary => "annual.",
        _ => null
    };

    /// <summary>The tables a Document Table block can print, by name; each name starts with its kind's prefix.</summary>
    public static IReadOnlyList<string> TableNames { get; } = new[]
    {
        "dose.facts", "dose.results", "dose.inputs", "dose.steps", "dose.skinDoseMap", "dose.reference", "dose.recalculation",
        "dose.followUpPlan", "dose.notes", "annual.summary", "annual.units", "annual.sessions"
    };

    /// <summary>True when a Document Table naming <paramref name="table"/> prints something in a template of this scope.</summary>
    public static bool HasTable(string? scope, string? table) =>
        PrefixOf(scope) is { } prefix && table is not null && table.StartsWith(prefix, StringComparison.Ordinal);

    /// <summary>The canonical form of a scope: "Any", a modality or a template kind; null when it is none of them.</summary>
    public static string? Canonical(string? scope)
    {
        if (string.Equals(scope?.Trim(), "Any", StringComparison.OrdinalIgnoreCase)) return "Any";
        if (Of(scope) is { } kind) return kind;
        return Modalities.Normalize(scope) is { } m && Array.IndexOf(Modalities.All, m) >= 0 ? m : null;
    }
}
