using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services;

/// <summary>
/// Readings for the practice suites: each demonstration test starts from a completed practice report of its model's kind (the
/// golden cases in <c>DemoData/demo-readings.json</c>, built by <c>DemoData/build-readings.py</c>), with every measured reading
/// moved a little (seeded) so no two tests are the same. Its Pass/Fail-style choice cells and checklists are answered as a
/// physicist finishing a clean survey would. About <see cref="FailShare"/> of the tests are made to fail: one reading is pushed
/// out of tolerance. Every test must evaluate cleanly with its suite (no Incomplete result).
/// </summary>
public static partial class DemoDataService
{
    /// <summary>The share of practice-suite tests made to have a failing result.</summary>
    internal const double FailShare = 0.1;

    /// <summary>A completed report's readings, laid out on its suite's input pages.</summary>
    internal sealed record ReadingCase(string Id, string Suite, string Modality, string Make, string Model,
        IReadOnlyList<(string Key, string Value)> Unit, IReadOnlyDictionary<string, string?> Cells,
        IReadOnlyDictionary<string, IReadOnlyList<string?>> Tables, IReadOnlyList<string> NotPerformed)
    {
        /// <summary>The input pages the readings are on.</summary>
        public IEnumerable<string> PageIds => Cells.Keys.Concat(Tables.Keys).Select(k => k[..k.IndexOf('.')]).Distinct(StringComparer.Ordinal);
    }

    /// <summary>The built-in reading cases (embedded <c>DemoData.demo-readings.json</c>), read once.</summary>
    internal static class DemoReadings
    {
        private static readonly Lazy<Dictionary<string, ReadingCase>> Cases = new(Load);

        public static IReadOnlyCollection<ReadingCase> All => Cases.Value.Values;

        public static ReadingCase? Case(string id) => Cases.Value.GetValueOrDefault(id);

        private static Dictionary<string, ReadingCase> Load()
        {
            using var stream = typeof(DemoDataService).Assembly.GetManifestResourceStream("DemoData.demo-readings.json")
                               ?? throw new FileNotFoundException("The built-in demonstration readings are missing.", "demo-readings.json");
            using var doc = JsonDocument.Parse(stream);
            var cases = new Dictionary<string, ReadingCase>(StringComparer.Ordinal);
            foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray())
            {
                var unit = c.GetProperty("unit").EnumerateObject().Select(p => (p.Name, Text(p.Value) ?? string.Empty)).ToList();
                var cells = c.GetProperty("cells").EnumerateObject().ToDictionary(p => p.Name, p => Text(p.Value), StringComparer.Ordinal);
                var tables = c.GetProperty("tables").EnumerateObject().ToDictionary(p => p.Name,
                    p => (IReadOnlyList<string?>)p.Value.EnumerateArray().Select(Text).ToList(), StringComparer.Ordinal);
                var notPerformed = c.GetProperty("notPerformed").EnumerateArray().Select(e => e.GetString()!).ToList();
                var id = c.GetProperty("case").GetString()!;
                cases[id] = new ReadingCase(id, c.GetProperty("suite").GetString()!, c.GetProperty("modality").GetString()!,
                    c.GetProperty("make").GetString()!, c.GetProperty("model").GetString()!, unit, cells, tables, notPerformed);
            }
            return cases;
        }

        private static string? Text(JsonElement v) => v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble().ToString("R", CultureInfo.InvariantCulture),
            JsonValueKind.String => v.GetString(),
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            _ => null
        };
    }

    /// <summary>
    /// The reading cases a unit of this model can be tested with on its resolved suite: the model's own cases whose pages the
    /// suite has, those whose unit fields agree with the session's unit attribute snapshot first. Empty when the suite is not a
    /// practice suite (the readings then come from each test's sample settings, as before).
    /// </summary>
    private static List<ReadingCase> CasesFor(DemoSpec spec, ResolvedSuite resolved, string? snapshot, string unitType)
    {
        var pages = resolved.Pages.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var usable = spec.Cases.Select(DemoReadings.Case).OfType<ReadingCase>()
            .Where(c => c.Modality == unitType && c.PageIds.All(pages.Contains)).ToList();
        if (usable.Count == 0) return usable;
        var attributes = UnitAttributeReader.FromSnapshot(snapshot, unitType);
        bool Agrees(ReadingCase c) => c.Unit.All(f => !attributes.TryGetValue(f.Key, out var a) || a.Value is null ||
                                                      string.Equals(Display(a.Value.Value), f.Value, StringComparison.OrdinalIgnoreCase));
        var agreeing = usable.Where(Agrees).ToList();
        return agreeing.Count > 0 ? agreeing : usable;
    }

    private static string Display(FormulaValue value) =>
        value.IsBoolean ? value.Boolean ? "Yes" : "No"
        : value.IsText ? value.Text
        : value.IsNumber ? value.Number.ToString("R", CultureInfo.InvariantCulture)
        : string.Empty;

    /// <summary>What a reading case gives on a unit's resolved suite as it is: the tests it leaves Incomplete and those that fail.</summary>
    internal sealed record CaseBaseline(ReadingCase Case, HashSet<string> Incomplete, HashSet<string> Failed)
    {
        public int Problems => Incomplete.Count + Failed.Count;
    }

    /// <summary>
    /// Each reading case evaluated unchanged on the unit's suite, the cleanest first (fewest Incomplete and failing results): a
    /// completed report may lack the readings of a test the suite has, or have a real failure in it.
    /// </summary>
    private static List<CaseBaseline> Baselines(IEnumerable<ReadingCase> cases, ResolvedSuite resolved, string? snapshot, string unitType)
    {
        var unit = UnitAttributeReader.FromSnapshot(snapshot, unitType);
        var answers = ChecklistAnswers(resolved);
        return cases.Select(c =>
            {
                var entries = EntriesOf(c);
                AnswerChoices(resolved, entries);
                var results = Evaluate(resolved, entries, answers, MarksOf(c, resolved), unit);
                return new CaseBaseline(c,
                    results.Values.Where(r => r.Evaluation.Status == TestStatus.Incomplete).Select(r => r.TestId).ToHashSet(StringComparer.Ordinal),
                    results.Values.Where(r => r.Evaluation.Status == TestStatus.Fail).Select(r => r.TestId).ToHashSet(StringComparer.Ordinal));
            })
            .OrderBy(b => b.Problems).ToList();
    }

    private static HashSet<string> MarksOf(ReadingCase reading, ResolvedSuite resolved) =>
        reading.NotPerformed.Where(id => resolved.Find(id) is not null).ToHashSet(StringComparer.Ordinal);

    private static Dictionary<string, IReadOnlyDictionary<string, string?>> ChecklistAnswers(ResolvedSuite resolved) =>
        resolved.TestList.Where(t => t.IsChecklist).ToDictionary(t => t.Id,
            t => (IReadOnlyDictionary<string, string?>)t.Inputs.ToDictionary(i => i.Id, _ => (string?)TestStatus.ItemPass, StringComparer.Ordinal),
            StringComparer.Ordinal);

    /// <summary>
    /// Fills a new test session's results from a reading case: readings moved by about 0.6 % (seeded), choice cells and
    /// checklists answered, the case's Not performed marks kept, everything evaluated with the suite. A test the case has no
    /// readings for is marked Not performed, and so is a test the case itself fails, unless the session is to fail
    /// (<paramref name="fail"/>): then the case's own failure stays, or, when it has none, one reading is pushed out of
    /// tolerance until a test fails. A variation that leaves a result Incomplete, or fails when it should pass, is tried again;
    /// the case's own readings are the last resort.
    /// </summary>
    private static void FillPractice(TestSession session, ResolvedSuite resolved, CaseBaseline baseline, string unitType, Random random, bool fail)
    {
        var reading = baseline.Case;
        var unit = UnitAttributeReader.FromSnapshot(session.UnitAttributes, unitType);
        var marked = MarksOf(reading, resolved);
        marked.UnionWith(baseline.Incomplete);
        var spike = fail && baseline.Failed.Count == 0;
        if (!fail) marked.UnionWith(baseline.Failed);
        var answers = ChecklistAnswers(resolved);

        (Dictionary<string, PageEntries> Entries, Dictionary<string, SuiteTestResult> Results)? chosen = null, fallback = null;
        const int attempts = 12;
        for (var attempt = 0; attempt <= attempts && chosen is null; attempt++)
        {
            var entries = EntriesOf(reading);
            if (attempt < attempts)
            {
                Vary(entries, resolved.Pages, random, attempt < 4 || fail ? 0.006 : 0.002);
                if (spike) Spike(entries, resolved.Pages, random);
            }
            AnswerChoices(resolved, entries);
            var results = Evaluate(resolved, entries, answers, marked, unit);
            var clean = results.Values.All(r => r.Evaluation.Status != TestStatus.Incomplete);
            var failed = results.Values.Any(r => r.Evaluation.Status == TestStatus.Fail);
            if (clean && failed == fail) chosen = (entries, results);
            else if (clean && fallback is null && !failed) fallback = (entries, results);
            else if (attempt == attempts) fallback ??= (entries, results);
        }
        var (pageEntries, evaluated) = chosen ?? fallback!.Value;

        var analysis = PageReadAnalysis.Analyze(resolved.Pages, resolved.TestList);
        foreach (var result in session.Results)
        {
            if (!evaluated.TryGetValue(result.TestId, out var e)) continue;
            var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            if (answers.TryGetValue(result.TestId, out var answer))
                foreach (var (key, value) in answer) inputs[key] = value;
            foreach (var page in resolved.Pages)
            {
                var reads = page.Test == result.TestId ||
                            page.Test is null && analysis.Readers.TryGetValue(page.Id, out var readers) && readers.Contains(result.TestId);
                if (!reads || !pageEntries.TryGetValue(page.Id, out var entries)) continue;
                foreach (var ((table, column, row), value) in entries.Values) inputs[PageKeys.TableCell(page.Id, table, column, row)] = value;
                foreach (var (cell, value) in entries.Cells) inputs[PageKeys.Cell(page.Id, cell)] = value;
            }
            if (marked.Contains(result.TestId)) inputs[":markedNotPerformed"] = "true";
            result.Inputs = inputs;
            result.ResultValue = e.StoredValue;
            result.Status = e.Evaluation.Status;
            result.LimitMin = e.LimitMin;
            result.LimitMax = e.LimitMax;
            result.LimitMinExclusive = e.LimitMinExclusive;
            result.LimitMaxExclusive = e.LimitMaxExclusive;
            result.Notes = e.Evaluation.Status == TestStatus.Fail ? "Out of tolerance: service called (demonstration data)." : null;
        }
        session.Notes = evaluated.Values.Any(r => r.Evaluation.Status == TestStatus.Fail)
            ? "The evaluation found a result out of tolerance (see the follow-up). Service was called; the unit may be used for " +
              "clinical studies once the item is corrected and retested. (Demonstration data.)"
            : "The evaluation identified no problems with this imaging system that would affect the quality of diagnostic images. " +
              "This unit can be used for clinical studies. (Demonstration data.)";
    }

    /// <summary>
    /// Fills a sample test session (the report designer's canvas, never saved) from the cleanest reading case of the unit type:
    /// the cases named first, else any case of the type whose pages the suite has. Seeded, so the same arguments give the same
    /// readings. With <paramref name="fail"/> one test fails (the case's own failure or a reading pushed out of tolerance).
    /// False when the unit type has no usable case; the session is then left as it was.
    /// </summary>
    internal static bool FillSample(TestSession session, ResolvedSuite resolved, string unitType, IEnumerable<string> caseIds, int seed, bool fail)
    {
        var pages = resolved.Pages.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        bool Usable(ReadingCase c) => c.Modality == unitType && c.PageIds.All(pages.Contains);
        var cases = caseIds.Select(DemoReadings.Case).OfType<ReadingCase>().Where(Usable).ToList();
        if (cases.Count == 0) cases = DemoReadings.All.Where(Usable).ToList();
        if (cases.Count == 0) return false;
        var baselines = Baselines(cases, resolved, session.UnitAttributes, unitType);
        FillPractice(session, resolved, baselines[0], unitType, new Random(seed), fail);
        return true;
    }

    /// <summary>Evaluates the whole resolved suite on these page entries (as the testing dialog does).</summary>
    internal static Dictionary<string, SuiteTestResult> Evaluate(ResolvedSuite resolved, IReadOnlyDictionary<string, PageEntries> entries,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> answers, ISet<string> marked,
        IReadOnlyDictionary<string, UnitAttributeValue> unit)
    {
        var pages = resolved.Pages.ToDictionary(p => p.Id, p => PageSlots.From(p, entries.TryGetValue(p.Id, out var e) ? e : new PageEntries()),
            StringComparer.Ordinal);
        return SuiteTestEvaluator.EvaluateSuite(resolved.TestList, resolved.Constants, answers, marked, unit, resolved.LeftOutIds.ToList(), pages)
            .ToDictionary(r => r.TestId, StringComparer.Ordinal);
    }

    private static Dictionary<string, PageEntries> EntriesOf(ReadingCase reading)
    {
        var pages = new Dictionary<string, PageEntries>(StringComparer.Ordinal);
        PageEntries Page(string id) => pages.TryGetValue(id, out var e) ? e : pages[id] = new PageEntries();
        foreach (var (key, value) in reading.Cells)
        {
            var dot = key.IndexOf('.');
            if (value is not null) Page(key[..dot]).Cell(key[(dot + 1)..], value);
        }
        foreach (var (key, values) in reading.Tables)
        {
            var parts = key.Split('.');
            for (var row = 1; row <= values.Count; row++)
                if (values[row - 1] is { } value) Page(parts[0]).TableCell(parts[1], parts[2], row, value);
        }
        return pages;
    }

    /// <summary>The measured readings of the entries (reading cells and reading-column cells that hold a measurement).</summary>
    private static List<(PageEntries Entries, string? Cell, (string Table, string Column, int Row) Key)> Measurements(
        Dictionary<string, PageEntries> entries, IReadOnlyList<SuitePage> pages)
    {
        var found = new List<(PageEntries, string?, (string, string, int))>();
        foreach (var page in pages)
        {
            if (!entries.TryGetValue(page.Id, out var e)) continue;
            foreach (var cell in page.Cells.Where(c => c.Kind == PageColumn.Reading))
                if (IsMeasurement(e.Cell(cell.Id))) found.Add((e, cell.Id, default));
            foreach (var table in page.Tables)
            {
                var columns = table.Columns.Where(c => c.Kind == PageColumn.Reading).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var key in e.Values.Keys.Where(k => k.Table == table.Id && columns.Contains(k.Column)).OrderBy(k => k.Column, StringComparer.Ordinal).ThenBy(k => k.Row))
                    if (IsMeasurement(e.Values[key])) found.Add((e, null, key));
            }
        }
        return found;
    }

    /// <summary>
    /// True for a reading a meter or phantom gives (a number with decimals, or a whole number from 1000, like counts); whole
    /// numbers below 1000 are mostly settings (kVp, mAs, ms, distances) and phantom scores, and stay as they are.
    /// </summary>
    private static bool IsMeasurement(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v != 0 &&
        (Decimals(text!) > 0 || Math.Abs(v) >= 1000);

    private static int Decimals(string text)
    {
        if (text.Contains('E') || text.Contains('e')) return 4;
        var dot = text.IndexOf('.');
        return dot < 0 ? 0 : Math.Min(6, text.Length - dot - 1);
    }

    private static string Scaled(string text, double factor)
    {
        var value = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) * factor;
        var decimals = Decimals(text);
        return Math.Round(value, decimals).ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    /// <summary>Moves every measured reading by a seeded relative amount (standard deviation <paramref name="spread"/>).</summary>
    private static void Vary(Dictionary<string, PageEntries> entries, IReadOnlyList<SuitePage> pages, Random random, double spread)
    {
        foreach (var (e, cell, key) in Measurements(entries, pages))
        {
            var factor = 1 + Gaussian(random) * spread;
            if (cell is not null) e.Cell(cell, Scaled(e.Cell(cell)!, factor));
            else e.TableCell(key.Table, key.Column, key.Row, Scaled(e.TableCell(key.Table, key.Column, key.Row)!, factor));
        }
    }

    /// <summary>Pushes one measured reading (picked at random) 30 to 45 % up or down: what makes a test fail.</summary>
    private static void Spike(Dictionary<string, PageEntries> entries, IReadOnlyList<SuitePage> pages, Random random)
    {
        var found = Measurements(entries, pages);
        if (found.Count == 0) return;
        var (e, cell, key) = found[random.Next(found.Count)];
        var factor = random.NextDouble() < 0.5 ? 0.55 + random.NextDouble() * 0.15 : 1.3 + random.NextDouble() * 0.15;
        if (cell is not null) e.Cell(cell, Scaled(e.Cell(cell)!, factor));
        else e.TableCell(key.Table, key.Column, key.Row, Scaled(e.TableCell(key.Table, key.Column, key.Row)!, factor));
    }

    private static readonly string[] CleanAnswers = { "Pass", "Yes", "OK", "Ok" };

    /// <summary>
    /// Answers every empty Pass/Fail-style choice cell in a used row (any row of a fixed table that has only choice and text
    /// columns) with the first of Pass / Yes / OK its column offers, unless the column has a default for that row.
    /// </summary>
    private static void AnswerChoices(ResolvedSuite suite, Dictionary<string, PageEntries> entries)
    {
        foreach (var page in suite.Pages)
        {
            var e = entries.TryGetValue(page.Id, out var found) ? found : entries[page.Id] = new PageEntries();
            foreach (var table in page.Tables)
            {
                var choiceOnly = table.Columns.All(col => col.Kind is PageColumn.Choice or PageColumn.Text);
                var rows = choiceOnly && table.Rows.Mode == PageRows.Fixed ? Enumerable.Range(1, table.Rows.Labels?.Count ?? 0).ToList()
                    : e.Values.Keys.Where(k => k.Table == table.Id).Select(k => k.Row).Distinct().ToList();
                foreach (var column in table.Columns.Where(col => col.Kind == PageColumn.Choice))
                {
                    if (CleanAnswers.FirstOrDefault(v => column.Items?.Contains(v) == true) is not { } answer) continue;
                    foreach (var row in rows)
                        if (string.IsNullOrEmpty(e.TableCell(table.Id, column.Id, row)) &&
                            PageGrid.HasCell(table, column, row) && PageGrid.Value(table, column, row) is null)
                            e.TableCell(table.Id, column.Id, row, answer);
                }
            }
            if (e.Values.Count == 0 && e.Cells.Count == 0) entries.Remove(page.Id);
        }
    }
}
