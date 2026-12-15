using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// Formula rules (WP-69, architecture.md D139): a Complete or signed test session opens with the rules it was saved with, so it
/// shows exactly what was signed; a draft, a new test session and a trial run use the newest rules. Saving an amendment of a test
/// session saved with older rules re-evaluates it with the newest ones; when they also change its test list (a condition that
/// holds differently), nothing is saved and the dialog reopens on the revised test list first, so the amendment holds exactly the
/// tests it will reopen and report with. On opening, a notice names each test added or left out, each result and each calculated
/// page cell that this would change (as for shielding verifications, D125). A test session saved by a newer Olympus with newer
/// rules opens read-only.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Set while an amendment is evaluated and saved with the newest rules; cleared when the save ends, however it ends.</summary>
    private FormulaRuleSet? _amendmentRules;

    /// <summary>The rules of the record this dialog last saved (null until it saves): what the dialog shows once a save has committed.</summary>
    private FormulaRuleSet? _savedRules;

    /// <summary>
    /// Raised in place of a save when the newest rules change the test list of an amendment: the dialog to show instead of this one,
    /// on the revised test list, with everything entered and nothing saved yet. This dialog has closed by then.
    /// </summary>
    public event Action<TestSessionEditorViewModel>? Replaced;

    /// <summary>True once this dialog has closed for the one raised by <see cref="Replaced"/>.</summary>
    public bool IsReplaced { get; private set; }

    /// <summary>The formula rules this dialog evaluates with: the test session's (<see cref="TestSession.Rules"/>) until an amendment is saved.</summary>
    internal FormulaRuleSet Rules => _amendmentRules ?? _savedRules ?? _stamp?.Rules ?? FormulaRuleSets.Newest;

    /// <summary>Evaluates every suite test as the dialog opens; then the notice of newer rules, or for a signed test session saved with older rules the notice of what an amendment changes.</summary>
    private void EvaluateOnOpen()
    {
        if (_graph is null) return;
        foreach (var id in _graph.Order.Concat(_graph.Unordered)) EvaluateSuiteEntry(id);
        if (_stamp?.HasNewerRules == true) InfoMessage = FormulaRuleSets.NewerRulesText;
        else if (!IsReadOnly && IsSigned && Rules != FormulaRuleSets.Newest && FormulaRulesNotice() is { } notice) InfoMessage = notice;
    }

    /// <summary>
    /// The notice naming each test the newest rules add or leave out, each result and each calculated page cell they give differently
    /// (a separate evaluation, nothing shown changes); null when none does.
    /// </summary>
    private string? FormulaRulesNotice()
    {
        if (_suite is null) return null;
        var revised = RevisedSuite() ?? _suite;
        var (before, beforePages) = EvaluateAll(Rules, _suite);
        var (after, afterPages) = EvaluateAll(FormulaRuleSets.Newest, revised);
        var changes = new List<string>();
        foreach (var entry in Tests)
        {
            if (entry.SuiteTest is not { } test || !before.TryGetValue(test.Id, out var old) || !after.TryGetValue(test.Id, out var now)) continue;
            if (old.Evaluation.Status == now.Evaluation.Status && Nullable.Equals(old.StoredValue, now.StoredValue)) continue;
            changes.Add($"{entry.Name}: {Shown(entry, old)} → {Shown(entry, now)}");
        }

        foreach (var page in InputPages)
            if (beforePages.TryGetValue(page.Definition.Id, out var oldPage) && afterPages.TryGetValue(page.Definition.Id, out var newPage))
                changes.AddRange(CellChanges(oldPage, newPage));

        var parts = new List<string>();
        if (ListChangeText(revised) is { } list) parts.Add(list);
        if (changes.Count > 0) parts.Add("changes " + string.Join("; ", changes));
        return parts.Count == 0 ? null
            : "Saving an amendment re-evaluates this test with the current formula rules, which " + string.Join("; and ", parts) + ".";
    }

    private static string Shown(TestEntryViewModel entry, SuiteTestResult result) =>
        result.Evaluation.Value is { } value ? $"{entry.Definition.FormatResult(value)} {result.Evaluation.Status}" : result.Evaluation.Status;

    /// <summary>"Page › Cell: old → new" for each calculated page cell and table cell whose shown value differs.</summary>
    private static IEnumerable<string> CellChanges(PageSlots before, PageSlots after)
    {
        var name = before.Definition.Name;
        foreach (var cell in before.Definition.Cells.Where(c => c.Kind == PageColumn.Calculated))
        {
            var old = CellText(before.Cells.GetValueOrDefault(cell.Id), cell.Decimals);
            var now = CellText(after.Cells.GetValueOrDefault(cell.Id), cell.Decimals);
            if (old != now) yield return $"{name} › {cell.Label ?? cell.Id}: {old} → {now}";
        }

        foreach (var table in before.Definition.Tables)
        {
            if (!before.Tables.TryGetValue(table.Id, out var oldTable) || !after.Tables.TryGetValue(table.Id, out var newTable)) continue;
            foreach (var column in table.Columns.Where(c => c.Kind == PageColumn.Calculated))
                for (var row = 1; row <= oldTable.RowCount; row++)
                {
                    var old = CellText(oldTable.Cells.GetValueOrDefault((column.Id, row)), column.Decimals);
                    var now = CellText(newTable.Cells.GetValueOrDefault((column.Id, row)), column.Decimals);
                    if (old != now) yield return $"{name} › {table.Label ?? table.Id} › {column.Label ?? column.Id} row {row}: {old} → {now}";
                }
        }
    }

    /// <summary>A calculated cell as the page shows it: its error code, Yes / No, or the number to its decimals (2 by default).</summary>
    private static string CellText(CellSlot? cell, int? decimals) => cell switch
    {
        { Error: { } error } => error.Code,
        { Value: { IsBoolean: true } value } => value.Boolean ? "Yes" : "No",
        { Value: { IsNumber: true } value } => value.Number.ToString("F" + Math.Clamp(decimals ?? 2, 0, 6), CultureInfo.CurrentCulture),
        { Value: { IsText: true } value } => value.Text,
        _ => "(empty)"
    };

    /// <summary>Every suite test's result with <paramref name="rules"/> on <paramref name="suite"/>'s test list, on fresh page slots, in dependency order.</summary>
    private (Dictionary<string, SuiteTestResult> Results, Dictionary<string, PageSlots> Pages) EvaluateAll(FormulaRuleSet rules, ResolvedSuite suite)
    {
        var results = new Dictionary<string, SuiteTestResult>(StringComparer.Ordinal);
        var pages = new Dictionary<string, PageSlots>(StringComparer.Ordinal);
        if (_graph is null) return (results, pages);
        foreach (var (id, carried) in _suiteResults)
            if (!_suiteEntries.ContainsKey(id)) results[id] = carried;   // the carried results of a retest
        foreach (var page in InputPages)
            if (!_pageRevisions[page.Definition.Id].Conflict) pages[page.Definition.Id] = PageSlots.From(page.Definition, page.Entries());
        PageEvaluator.Evaluate(pages, suite.TestList, suite.Constants, _unitAttributes, rules, everyItem: true);
        var graph = ReferenceEquals(suite, _suite) ? _graph : SuiteDependencyGraph.Build(suite.TestList);
        foreach (var id in graph.Order.Concat(graph.Unordered))
            if (_suiteEntries.TryGetValue(id, out var entry) && suite.Find(id) is { } found)
                results[id] = SuiteTestEvaluator.Evaluate(found.Test, entry.Values(), suite.Constants, results, entry.NotPerformed, _unitAttributes,
                    suite.LeftOutIds, pages, evaluatePages: false, rules: rules);
        return (results, pages);
    }

    /// <summary>The suite of the test session's stamp resolved with the newest rules: the tests an amendment holds; null on the protocol path.</summary>
    private ResolvedSuite? RevisedSuite() =>
        _suite is null || _stamp?.SuiteVersionId is null ? null : ReleaseManager.AssignmentFor(_stamp, rules: FormulaRuleSets.Newest)?.Resolved;

    /// <summary>"leaves out A, B and adds C" for the tests shown here that <paramref name="revised"/> leaves out and the tests it adds; null when it holds the same tests.</summary>
    private string? ListChangeText(ResolvedSuite revised)
    {
        if (_suite is null || SameTests(revised)) return null;
        var before = _suite.TestList.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var after = revised.TestList.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var leftOut = Tests.Where(t => t.SuiteTest is { } test && !after.Contains(test.Id)).Select(t => t.Name).ToList();
        // A retest holds only the tests it retests: a test the revised rules add is not one of them.
        var added = IsRetest ? new List<string>() : revised.TestList.Where(t => !before.Contains(t.Id)).Select(t => t.Name).ToList();
        var parts = new List<string>();
        if (leftOut.Count > 0) parts.Add("leaves out " + string.Join(", ", leftOut));
        if (added.Count > 0) parts.Add("adds " + string.Join(", ", added));
        if (parts.Count == 0) return null;
        // A follow-up the signed save opened for a test left out is not closed: the physicist decides.
        var open = TestIssues.OpenTestIds(_existing?.Id);
        var followUps = Tests.Where(t => t.SuiteTest is { } test && !after.Contains(test.Id) && open.Contains(t.Definition.Id))
            .Select(t => $"{t.Name}'s open follow-up stays open").ToList();
        return string.Join(" and ", parts) + (followUps.Count == 0 ? string.Empty : "; " + string.Join("; ", followUps));
    }

    private bool SameTests(ResolvedSuite revised) =>
        _suite is not null &&
        _suite.TestList.Select(t => t.Id).SequenceEqual(revised.TestList.Select(t => t.Id), StringComparer.Ordinal) &&
        _suite.LeftOutIds.SequenceEqual(revised.LeftOutIds, StringComparer.Ordinal);

    /// <summary>
    /// The test session to save as an amendment: one saved with older rules is first re-evaluated with the newest (WP-69). Null when
    /// the newest rules change its test list: then nothing is saved and <see cref="Replaced"/> has shown the dialog on the revised list.
    /// </summary>
    private TestSession? BuildAmendment()
    {
        if (Rules != FormulaRuleSets.Newest)
        {
            if (RevisedSuite() is { } revised && !SameTests(revised))
            {
                ReplaceWith(revised);
                return null;
            }

            UseRules(FormulaRuleSets.Newest);
        }

        return BuildSession(TestSession.Complete);
    }

    /// <summary>Once <paramref name="session"/> has committed: the dialog holds the saved record (its id, its rules, its pages) and nothing unsaved.</summary>
    private void Stored(TestSession session)
    {
        RecordPageSave(session);
        _sessionId = session.Id;
        _savedRules = session.Rules;
        Result = session;
        _savedState = CurrentState();
        _autosavedState = _savedState;
        ClearRecovery();   // saved: the autosave file is no longer needed
        StoreTime();   // TST.03: the test timer's time so far goes with the save
        StoreOpenTest();
    }

    /// <summary>
    /// The message when the save committed but a later step (the retest link) failed. The dialog stays on what was
    /// saved; the amendment reason is cleared, so saving again is a new amendment with its own reason, never the same one twice.
    /// </summary>
    private string StoredButFailed(string error)
    {
        if (IsSigned)
        {
            AmendmentReason = null;
            _savedState = CurrentState();
        }

        return $"The test was saved, but Olympus could not finish: {error}";
    }

    /// <summary>After a failed save: back to the stored rules, so the dialog and its Export PDF show what is stored, not the amendment that failed.</summary>
    private void RestoreStoredRules()
    {
        if (_amendmentRules is not null) UseRules(null);
    }

    /// <summary>Evaluates every suite test and page again with <paramref name="rules"/> (null: the test session's own).</summary>
    private void UseRules(FormulaRuleSet? rules)
    {
        _amendmentRules = rules;
        if (_graph is null) return;
        RebuildPageSlots();
        foreach (var id in _graph.Order.Concat(_graph.Unordered)) EvaluateSuiteEntry(id);
        UpdatePageDisplay();
        UpdateSummary();
    }

    /// <summary>
    /// Each test shown here that <paramref name="revised"/> leaves out keeps its row from the stored record, unchanged (whatever was
    /// entered for it here) and marked <see cref="TestResult.LeftOutByRules"/>, so the amendment records it but nothing counts it.
    /// </summary>
    private void KeepStoredRowsOfLeftOutTests(TestSession session, ResolvedSuite revised)
    {
        var kept = revised.TestList.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in Tests.Where(t => t.SuiteTest is { } test && !kept.Contains(test.Id)))
        {
            bool Same(TestResult r) => string.Equals(r.TestId, entry.Definition.Id, StringComparison.OrdinalIgnoreCase);
            session.Results.RemoveAll(Same);
            if (_existing?.Results.FirstOrDefault(Same) is not { } stored) continue;
            var row = stored.Copy();
            row.LeftOutByRules = true;
            session.Results.Add(row);
        }

        session.OverallResult = TestStatus.Overall(session.CountedResults.Select(r => r.Status));
    }

    /// <summary>Closes this dialog for one on <paramref name="revised"/>'s test list with everything entered here, unsaved, evaluated with the newest rules.</summary>
    private void ReplaceWith(ResolvedSuite revised)
    {
        var change = ListChangeText(revised) ?? "changes the tests";
        var session = BuildSession(TestSession.Complete);
        session.FormulaRules = FormulaRuleSets.NewestStored;
        KeepStoredRowsOfLeftOutTests(session, revised);
        var next = new TestSessionEditorViewModel(_dialog, Site, Unit, revised, session, mode: Mode) { AmendmentReason = AmendmentReason };
        // A Not performed that was worked out here (not marked) stays worked out; the constructor reads a stored one as marked.
        foreach (var entry in next.Tests)
            if (entry.NotPerformed && Tests.FirstOrDefault(t => t.Definition.Id == entry.Definition.Id) is { NotPerformed: false })
                entry.NotPerformed = false;
        next.UseRules(null);
        next.InfoMessage = $"With the current formula rules this test {change}. Check the tests, then save the amendment again.";
        next._savedState = null;   // nothing of the amendment is saved yet
        IsReplaced = true;
        FinishClosing();
        CloseForReplacement();
        Replaced?.Invoke(next);
    }
}
