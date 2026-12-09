using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Dosimetry;

// The audit of a saved dose report (WP-03d, M03-8, decision N6): every changed field by name, never the patient.
public static partial class DoseReports
{
    /// <summary>
    /// The audited fields of a save, old and new: the site and units by name, the exam facts, physicist, method, results and
    /// each input as <c>Input &lt;name&gt;</c>; a notes or follow-up plan change only as <see cref="NotesChanged"/>. The patient's name, MRN and
    /// date of birth are left out. Called before the
    /// update, so the stored results are the old ones.
    /// </summary>
    private static List<(string Field, string? Before, string? After)> Changes(SqliteTransaction transaction, DoseReport before,
        DoseReport after, string resultsJson)
    {
        var storedResults = Db.Query(transaction, "SELECT ResultsJson FROM DoseReports WHERE ID = $id", r => r.Str(0), ("$id", before.Id))
            .FirstOrDefault();
        var fields = new List<(string Field, string? Before, string? After)>
        {
            ("Site", SiteName(transaction, before.SiteId), SiteName(transaction, after.SiteId)),
            ("ExamType", before.ExamType, after.ExamType),
            ("ExamDate", Day(before.ExamDate), Day(after.ExamDate)),
            ("Physicist", before.Physicist, after.Physicist.NullIfBlank()),
            ("Method", before.Method, after.Method.NullIfBlank()),
            // Free text may hold patient details and the audit outlives the report: only the fact of a change is kept.
            ("Notes", null, string.Equals(before.Notes.NullIfBlank(), after.Notes.NullIfBlank(), StringComparison.Ordinal) ? null : NotesChanged),
            ("FollowUpPlan", null,
                string.Equals(before.FollowUpPlan.NullIfBlank(), after.FollowUpPlan.NullIfBlank(), StringComparison.Ordinal) ? null : NotesChanged),
            ("Units", UnitLabels(transaction, before.UnitIds), UnitLabels(transaction, after.UnitIds)),
            ("Results", storedResults, resultsJson),
        };
        foreach (var name in before.Inputs.Keys.Union(after.Inputs.Keys, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            fields.Add(($"Input {name}", before.Inputs.GetValueOrDefault(name), after.Inputs.GetValueOrDefault(name)));
        return fields;
    }

    /// <summary>The audit value of a changed Notes field (never the note text).</summary>
    public const string NotesChanged = "changed";

    private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? SiteName(SqliteTransaction transaction, int siteId) =>
        Db.Query(transaction, "SELECT SiteName FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", siteId)).FirstOrDefault();

    /// <summary>The units by serial number (never by row ID), sorted.</summary>
    private static string UnitLabels(SqliteTransaction transaction, IEnumerable<int> unitIds) =>
        string.Join("; ", unitIds.Distinct().Select(id => AuditTrail.UnitLabel(transaction, id)).OrderBy(l => l, StringComparer.OrdinalIgnoreCase));
}
