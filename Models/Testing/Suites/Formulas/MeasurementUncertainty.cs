using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>An instrument used in the test session and its calibration uncertainty.</summary>
public sealed record UncertaintyInstrument(string Name, CalibrationUncertainty Uncertainty);

/// <summary>
/// Works out the measurement uncertainty of suite test results (Q40, <see cref="ResultUncertainty"/>). Every reading an instrument measured is
/// moved by its standard uncertainty and the formula is worked out again: the calibration moves all readings of one quantity together (one
/// instrument read them all, so it cancels in a ratio), the spread of repeats moves the readings of one set. The changes of the result are
/// combined in quadrature. Nothing here changes a result, a limit or a status.
/// </summary>
public sealed partial class MeasurementUncertainty
{
    public required SuiteDependencyGraph Graph { get; init; }
    public required IReadOnlyDictionary<string, SuiteTest> Tests { get; init; }

    /// <summary>The entered values of a test, as <see cref="SuiteTestEvaluator.Evaluate"/> takes them.</summary>
    public required Func<string, IReadOnlyDictionary<string, string?>> ValuesOf { get; init; }

    /// <summary>The results as they are now, by test id (also the carried results of a retest).</summary>
    public required IReadOnlyDictionary<string, SuiteTestResult> Results { get; init; }

    public required IReadOnlyList<SuiteConstant> Constants { get; init; }
    public required IReadOnlyList<UncertaintyInstrument> Instruments { get; init; }
    public IReadOnlyDictionary<string, UnitAttributeValue>? Unit { get; init; }
    public IReadOnlyCollection<string>? LeftOut { get; init; }
    public FormulaRuleSet Rules { get; init; } = FormulaRuleSets.Newest;

    /// <summary>The input pages with what is entered on them, by page id.</summary>
    public IReadOnlyDictionary<string, (SuitePage Page, PageEntries Entries)> Pages { get; init; } =
        new Dictionary<string, (SuitePage, PageEntries)>(StringComparer.Ordinal);

    /// <summary>The pages a test reads.</summary>
    public Func<string, IEnumerable<string>> PagesOf { get; init; } = _ => Array.Empty<string>();

    /// <summary>One entered number: where it is, its value and the calibration uncertainty that applies to it.</summary>
    private sealed record Reading(string Owner, string Key, string? Table, string? Column, int Row, string? Unit, double Value,
        string Quantity, string Instrument, QuantityUncertainty Calibration, double Coverage, string? RepeatSet)
    {
        public bool OnPage => Owner.StartsWith('@');
    }

    /// <summary>The uncertainty of each of <paramref name="testIds"/> that has one (a numeric result an instrument with a recorded uncertainty measured).</summary>
    public IReadOnlyDictionary<string, ResultUncertainty> Of(IEnumerable<string> testIds)
    {
        var found = new Dictionary<string, ResultUncertainty>(StringComparer.Ordinal);
        var wanted = testIds.Where(id => Tests.TryGetValue(id, out var t) && !t.IsChecklist && Results.GetValueOrDefault(id)?.Evaluation.Value is not null)
            .ToHashSet(StringComparer.Ordinal);
        if (wanted.Count == 0 || !Instruments.Any(i => i.Uncertainty.HasAny)) return found;

        var chain = Upstream(wanted);
        var readings = chain.SelectMany(InputReadings).Concat(chain.SelectMany(PagesOf).Distinct(StringComparer.Ordinal).SelectMany(PageReadings)).ToList();
        if (readings.Count == 0) return found;

        var parts = wanted.ToDictionary(id => id, _ => new List<UncertaintyPart>(), StringComparer.Ordinal);
        var calibrated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in readings.GroupBy(r => (r.Quantity, r.Instrument)))
        {
            var one = group.First();
            foreach (var (id, change) in ChangeOf(chain, group.ToList(), r => r.Calibration.StandardFor(r.Value, r.Unit, r.Coverage) ?? 0, wanted))
            {
                parts[id].Add(new UncertaintyPart($"Calibration of {one.Instrument} ({one.Calibration.Text})", change));
                calibrated.Add(id);
            }
        }

        foreach (var set in readings.Where(r => r.RepeatSet is not null).GroupBy(r => (r.Owner, r.RepeatSet)))
        {
            var repeats = set.ToList();
            if (repeats.Count < 2) continue;
            var mean = repeats.Average(r => r.Value);
            var spread = Math.Sqrt(repeats.Sum(r => (r.Value - mean) * (r.Value - mean)) / (repeats.Count - 1)) / Math.Sqrt(repeats.Count);
            if (spread <= 0) continue;
            foreach (var (id, change) in ChangeOf(chain, repeats, _ => spread, wanted))
                parts[id].Add(new UncertaintyPart($"Spread of {repeats.Count} repeats", change));
        }

        // The ± joins the calibration and the repeats: without a calibration share in the result there is nothing to state.
        foreach (var id in calibrated)
            if (ResultUncertainty.Combine(parts[id]) is { } total) found[id] = total;
        return found;
    }

    /// <summary>The tests and every test they read, in evaluation order.</summary>
    private List<string> Upstream(IReadOnlySet<string> wanted)
    {
        var all = new HashSet<string>(wanted, StringComparer.Ordinal);
        var queue = new Queue<string>(wanted);
        while (queue.Count > 0)
            foreach (var id in Graph.DependsOn(queue.Dequeue()))
                if (Tests.ContainsKey(id) && all.Add(id)) queue.Enqueue(id);
        return Graph.Order.Where(all.Contains).ToList();
    }

    /// <summary>How far each wanted result moves when <paramref name="moved"/> move up or down by their standard uncertainty (the larger of the two).</summary>
    private IEnumerable<(string Id, double Change)> ChangeOf(IReadOnlyList<string> chain, IReadOnlyList<Reading> moved, Func<Reading, double> by, IReadOnlySet<string> wanted)
    {
        var up = Evaluate(chain, moved, by, 1);
        var down = Evaluate(chain, moved, by, -1);
        foreach (var id in up.Keys.Where(wanted.Contains))
        {
            if (Results[id].Evaluation.Value is not { } now) continue;
            var change = new[] { up[id], down.GetValueOrDefault(id) }.OfType<double>().Select(v => Math.Abs(v - now)).DefaultIfEmpty(0).Max();
            // Below the rounding of the arithmetic the reading has no share in the result.
            if (change > Math.Max(Math.Abs(now), 1) * 1e-10) yield return (id, change);
        }
    }

    /// <summary>The raw results of the tests the moved readings reach, with those readings moved.</summary>
    private Dictionary<string, double?> Evaluate(IReadOnlyList<string> chain, IReadOnlyList<Reading> moved, Func<Reading, double> by, int direction)
    {
        var inputs = moved.Where(r => !r.OnPage).ToLookup(r => r.Owner, StringComparer.Ordinal);
        var pageIds = moved.Where(r => r.OnPage).Select(r => r.Owner[1..]).ToHashSet(StringComparer.Ordinal);
        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in chain)
            if (inputs.Contains(id) || (pageIds.Count > 0 && PagesOf(id).Any(pageIds.Contains)) || Graph.DependsOn(id).Any(reached.Contains)) reached.Add(id);

        Dictionary<string, PageSlots>? slots = null;
        var read = reached.SelectMany(PagesOf).Where(Pages.ContainsKey).Distinct(StringComparer.Ordinal).ToList();
        if (read.Count > 0)
        {
            slots = new Dictionary<string, PageSlots>(StringComparer.Ordinal);
            foreach (var id in read)
            {
                var (page, entries) = Pages[id];
                slots[id] = PageSlots.From(page, Moved(entries, moved.Where(r => r.Owner == "@" + id), by, direction));
            }

            PageEvaluator.Evaluate(slots, reached.Select(id => Tests[id]).ToList(), Constants, Unit, Rules);
        }

        var others = new Dictionary<string, SuiteTestResult>(StringComparer.Ordinal);
        foreach (var (id, result) in Results) others[id] = result;
        var values = new Dictionary<string, double?>(StringComparer.Ordinal);
        foreach (var id in chain.Where(reached.Contains))
        {
            var entered = new Dictionary<string, string?>(ValuesOf(id), StringComparer.OrdinalIgnoreCase);
            foreach (var r in inputs[id]) entered[r.Key] = Text(r.Value + direction * by(r));
            others[id] = SuiteTestEvaluator.Evaluate(Tests[id], entered, Constants, others, false, Unit, LeftOut, slots, evaluatePages: false, rules: Rules);
            values[id] = others[id].Evaluation.Value;
        }

        return values;
    }

    private static PageEntries Moved(PageEntries entries, IEnumerable<Reading> moved, Func<Reading, double> by, int direction)
    {
        var copy = new PageEntries();
        foreach (var (key, value) in entries.Values) copy.Values[key] = value;
        foreach (var (key, value) in entries.Cells) copy.Cells[key] = value;
        foreach (var r in moved)
        {
            var text = Text(r.Value + direction * by(r));
            if (r.Table is null) copy.Cell(r.Key, text);
            else copy.TableCell(r.Table, r.Column!, r.Row, text);
        }

        return copy;
    }

    private static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ which readings an instrument measured

    private IEnumerable<Reading> InputReadings(string testId)
    {
        var test = Tests[testId];
        var values = ValuesOf(testId);
        var scope = test.Inputs.Select(i => new Field(i.Id, i.Label, i.Unit, i.IsMultiReading)).ToList();
        foreach (var input in test.Inputs)
        {
            if (Calibration(input.Unit) is not var (instrument, calibration, coverage, quantity)) continue;
            if (!IsMeasured(new Field(input.Id, input.Label, input.Unit, input.IsMultiReading), scope)) continue;
            var texts = ReadingKeys.ReadList(input, values);
            for (var i = 0; i < texts.Count; i++)
                if (TestFormat.TryParse(texts[i], out var value))
                    yield return new Reading(testId, input.IsMultiReading ? ReadingKeys.Key(input.Id, i + 1) : input.Id, null, null, 0, input.Unit, value,
                        quantity, instrument, calibration, coverage, input.IsMultiReading ? input.Id : null);
        }
    }

    private IEnumerable<Reading> PageReadings(string pageId)
    {
        if (!Pages.TryGetValue(pageId, out var entry)) yield break;
        var (page, entries) = entry;
        var cells = page.Cells.Where(c => c.Kind == PageColumn.Reading).Select(c => new Field(c.Id, c.Label, c.Unit, false)).ToList();
        foreach (var cell in cells)
        {
            if (Calibration(cell.Unit) is not var (instrument, calibration, coverage, quantity) || !IsMeasured(cell, cells)) continue;
            if (ReadingKeys.ParseNumber(entries.Cell(cell.Id)) is { } value)
                yield return new Reading("@" + pageId, cell.Id, null, null, 0, cell.Unit, value, quantity, instrument, calibration, coverage, null);
        }

        foreach (var table in page.Tables)
        {
            var columns = table.Columns.Where(c => c.Kind == PageColumn.Reading).ToList();
            var sets = RepeatColumns(columns);
            var fields = columns.Select(c => new Field(c.Id, c.Label, c.Unit, sets.ContainsKey(c.Id))).ToList();
            foreach (var ((tableId, columnId, row), text) in entries.Values)
            {
                if (tableId != table.Id || fields.FirstOrDefault(f => f.Id == columnId) is not { } field || ReadingKeys.ParseNumber(text) is not { } value) continue;
                var unit = table.Cells?.FirstOrDefault(c => c.Row == row && c.Column == columnId)?.Unit ?? field.Unit;
                if (Calibration(unit) is not var (instrument, calibration, coverage, quantity) || !IsMeasured(field, fields)) continue;
                yield return new Reading("@" + pageId, columnId, table.Id, columnId, row, unit, value, quantity, instrument, calibration, coverage,
                    sets.TryGetValue(columnId, out var set) ? $"{table.Id}.{set}.{row}" : null);
            }
        }
    }

    /// <summary>The instrument whose calibration covers the unit (the largest uncertainty when two do), or null.</summary>
    private (string Instrument, QuantityUncertainty Calibration, double Coverage, string Quantity)? Calibration(string? unit)
    {
        var best = Instruments
            .Select(i => (i.Name, Found: i.Uncertainty.For(unit), i.Uncertainty.Coverage))
            .Where(c => c.Found is not null)
            .OrderByDescending(c => c.Found!.Unit is not null)   // stated for the quantity: goes before an instrument's general uncertainty
            .ThenByDescending(c => c.Found!.StandardFor(1, unit, c.Coverage) ?? 0)
            .FirstOrDefault();
        return best.Found is null ? null : (best.Name, best.Found, best.Coverage, CalibrationUncertainty.QuantityOf(unit));
    }

    private sealed record Field(string Id, string? Label, string? Unit, bool IsRepeat);

    [GeneratedRegex(@"\b(meas|measured|reading|unfors|raysafe|piranha|radcal|meter)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MeasuredWords();

    [GeneratedRegex(@"\b(set|setting|nominal|nom|indicated|displayed|display|selected|programmed|reported|used|limit|target|reference|expected|previous|last year|recommended|drl|ad|notification|achievable|test kv)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SetWords();

    /// <summary>
    /// Whether an instrument measured the value. A value the unit was set to or displayed ("Set kVp", "Nominal", "Displayed") is not; a plain
    /// "kVp" or "Time" beside a measured one of the same quantity is the setting.
    /// </summary>
    private static bool IsMeasured(Field field, IReadOnlyList<Field> scope)
    {
        var label = $"{field.Label}";
        if (MeasuredWords().IsMatch(label)) return true;
        if (SetWords().IsMatch(label) || field.Id is "set" or "nom" or "nominal") return false;
        if (field.IsRepeat) return true;
        var quantity = CalibrationUncertainty.QuantityOf(field.Unit);
        return quantity is not ("V" or "s" or "A" or "As") ||
               !scope.Any(f => f.Id != field.Id && (f.IsRepeat || MeasuredWords().IsMatch($"{f.Label}")) && CalibrationUncertainty.QuantityOf(f.Unit) == quantity);
    }

    [GeneratedRegex(@"^(?<stem>.*?)(?<n>\d{1,3})$", RegexOptions.CultureInvariant)]
    private static partial Regex Numbered();

    /// <summary>Columns that hold repeats of one reading in a row: m1, m2, m3 in the same measurement unit. Column id to its set.</summary>
    private static Dictionary<string, string> RepeatColumns(IEnumerable<PageColumn> columns)
    {
        var sets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in columns.Select(c => (Column: c, Match: Numbered().Match(c.Id))).Where(x => x.Match.Success)
                     .GroupBy(x => (Stem: x.Match.Groups["stem"].Value, Unit: x.Column.Unit ?? string.Empty)))
        {
            var numbers = group.Select(x => int.Parse(x.Match.Groups["n"].Value, CultureInfo.InvariantCulture)).OrderBy(n => n).ToList();
            if (numbers.Count < 2 || numbers[0] != 1 || numbers[^1] != numbers.Count) continue;   // sr10, sr50: values at two settings
            foreach (var (column, _) in group) sets[column.Id] = group.Key.Stem + "#";
        }

        return sets;
    }
}
