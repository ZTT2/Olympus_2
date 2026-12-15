using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>
/// Checks the lines of a source of past results (Q37 a spreadsheet, Q38 a report) against the units, their suites and the results they
/// already have: each line is ready, needs a choice, is refused with its reason, or is left out. Nothing is made up: a result without
/// pass or fail is Recorded, a missing limit, physicist or overall result stays empty, and a value in another unit is refused. Pure
/// (the suites and stored results come through the two functions, each asked once per unit).
/// </summary>
public sealed class PastResultPlanner
{
    private const string ChooseText = "Choose";

    private readonly IReadOnlyList<PastUnit> _units;
    private readonly Func<int, PastSuite> _suiteOf;
    private readonly Func<int, IReadOnlyList<PastStoredResult>> _storedOf;
    private readonly PastUnit? _fixedUnit;
    private readonly DateTime _today;
    private readonly Dictionary<int, PastSuite> _suites = new();
    private readonly Dictionary<int, Dictionary<(DateTime, string), bool>> _stored = new();
    private readonly ILookup<string, PastUnit> _bySerial;
    private readonly ILookup<string, PastUnit> _byLocalId;

    /// <summary>False when every line is of one unit: its name on each row says nothing.</summary>
    private bool _namesUnit;

    /// <param name="fixedUnit">The unit the import was opened from: every line is its result; null reads the unit of each line.</param>
    public PastResultPlanner(IReadOnlyList<PastUnit> units, Func<int, PastSuite> suiteOf, Func<int, IReadOnlyList<PastStoredResult>> storedOf,
        PastUnit? fixedUnit, DateTime today)
    {
        _units = units;
        _suiteOf = suiteOf;
        _storedOf = storedOf;
        _fixedUnit = fixedUnit;
        _today = today;
        _bySerial = units.Where(u => !string.IsNullOrWhiteSpace(u.Serial)).ToLookup(u => u.Serial.Norm());
        _byLocalId = units.Where(u => !string.IsNullOrWhiteSpace(u.LocalId)).ToLookup(u => u.LocalId.Norm());
    }

    public PastSuite SuiteOf(int unitId) => _suites.TryGetValue(unitId, out var s) ? s : _suites[unitId] = _suiteOf(unitId);

    /// <summary>The one unit a text names by serial number, else by local ID; null when none or several do.</summary>
    public PastUnit? FindUnit(string? text)
    {
        var key = text.Norm();
        if (key.Length == 0) return null;
        var serial = _bySerial[key].ToList();
        if (serial.Count > 0) return serial.Count == 1 ? serial[0] : null;
        var local = _byLocalId[key].ToList();
        return local.Count == 1 ? local[0] : null;
    }

    public PastResultPlan Plan(IReadOnlyList<PastResultLine> lines, PastResultChoices choices)
    {
        _namesUnit = _fixedUnit is null && lines.Select(l => l.UnitId is { } id ? "#" + id.ToString(CultureInfo.InvariantCulture) : l.Unit.Norm()).Distinct(StringComparer.Ordinal).Skip(1).Any();
        var order = choices.DateOrder ?? PastResultText.ProvenOrder(lines.Select(l => l.Date));
        var questions = new Questions(choices);
        var rows = lines.Select(l => Check(l, order, questions)).ToList();
        RefuseDuplicates(rows);
        return new PastResultPlan(rows, questions.All(_units, this), PastResultText.HasAmbiguousDate(lines.Select(l => l.Date), _today), order, Group(rows));
    }

    // ------------------------------------------------------------------ one line

    private PastResultRow Check(PastResultLine line, PastDateOrder? order, Questions questions)
    {
        var dateText = line.Date.TextOr("no date");
        string TitleOf(string? unitText, string day, string testText) => string.Join(" · ", new[] { _namesUnit ? unitText : null, day, testText }.Where(t => t is not null));
        var title = TitleOf(line.Unit.TextOr("no unit"), dateText, line.Test.TextOr("no test"));
        var detail = string.Join(" · ", new[] { Join(line.Value, line.ResultUnit), line.Status, line.Physicist }.Where(t => !string.IsNullOrWhiteSpace(t)));
        PastResultRow Row(PastRowState state, string reason, PastResultValue? value = null) => new(line.Row, state, title, detail, reason, value);
        PastResultRow Refuse(string reason) => Row(PastRowState.Refused, reason);

        // What can never be imported comes first, so nobody answers a choice for it.
        if (string.IsNullOrWhiteSpace(line.Test) && line.TestId is null) return Refuse(line.Value is null ? "The row has no result." : "The row has no test.");
        if (line.Value is null && line.Status is null) return Refuse("No value and no pass or fail.");
        var date = PastResultText.Date(line.Date, order, _today);
        if (date.Problem is { } badDate) return Refuse(badDate);

        var unit = _fixedUnit ?? (line.UnitId is { } given ? _units.FirstOrDefault(u => u.Id == given) : null);
        if (unit is null && line.UnitId is not null) return Refuse("That unit no longer exists.");
        if (_fixedUnit is not null && unit is not null && line.Unit is { } named && FindUnit(named) is { } other && other.Id != unit.Id)
            return Refuse($"The row names another unit ({other.Label}).");
        if (_fixedUnit is not null && unit is not null && line.Unit is { } unknown && _units.Count > 0 && FindUnit(unknown) is null && unit.Serial is { Length: > 0 } own && unknown.Norm() != own.Norm())
            return Refuse($"The row names the unit \"{unknown}\", not {unit.Label}.");
        if (unit is null)
        {
            if (string.IsNullOrWhiteSpace(line.Unit)) return Refuse("The row names no unit.");
            unit = FindUnit(line.Unit);
            if (unit is null)
            {
                var answer = questions.Ask(PastQuestionKind.Unit, line.Unit.Norm(), line.Unit.Trim(), null, null);
                if (answer is null) return Row(PastRowState.NeedsChoice, $"{ChooseText} which unit \"{line.Unit}\" is.");
                if (answer.Value is null) return Row(PastRowState.LeftOut, string.Empty);
                unit = _units.FirstOrDefault(u => u.Id.ToString(CultureInfo.InvariantCulture) == answer.Value);
                if (unit is null) return Refuse("That unit no longer exists.");
            }

            title = TitleOf(unit.Label, dateText, line.Test.TextOr("no test"));
        }

        var suite = SuiteOf(unit.Id);
        if (suite.Tests.Count == 0) return Refuse(suite.Problem ?? $"No test suite is released for {unit.Modality}.");
        string? headerUnit = null, chosenName = null;
        var test = line.TestId is { } id ? suite.Tests.FirstOrDefault(t => Same(t.Id, id)) : PastTestNames.Find(line.Test!, suite.Tests, out headerUnit);
        if (test is null)
        {
            var key = unit.Modality.Norm() + "|" + line.Test.Norm();
            var answer = questions.Ask(PastQuestionKind.Test, key, (line.Test ?? line.TestId)!.Trim(), unit.Modality, unit);
            if (answer is null) return Row(PastRowState.NeedsChoice, $"{ChooseText} which test \"{line.Test}\" is.");
            if (answer.Value is null) return Row(PastRowState.LeftOut, string.Empty);
            test = suite.Tests.FirstOrDefault(t => ResolvedSuite.IdSet(t).Any(x => Same(x, answer.Value)));
            if (test is null) return Refuse("The chosen test is not in this unit's suite.");
            headerUnit = PastTestNames.Split(line.Test ?? string.Empty).Brackets is { } b && PastResultText.SameUnit(b, test.ResultUnit) ? b : null;
            chosenName = $"Test as given: \"{line.Test!.Trim()}\".";
        }

        title = TitleOf(unit.Label, date.Day?.ToIsoDay() ?? dateText, test.Name);

        var read = ReadResult(line, test, headerUnit, questions);
        if (read.Problem is { } problem) return Refuse(problem);
        if (read.Choice is { } choice) return Row(PastRowState.NeedsChoice, choice);
        if (read.LeftOut) return Row(PastRowState.LeftOut, string.Empty);
        if (date.NeedsOrder) return Row(PastRowState.NeedsChoice, $"\"{line.Date}\" can be two days. {ChooseText} the date order.");

        var value = read.Value! with { Unit = unit, Day = date.Day!.Value, DayText = line.Date!.Trim(), Note = string.Join(" ", new[] { read.Value.Note, chosenName }.Where(t => t is not null)).NullIfBlank() };
        detail = string.Join(" · ", new[]
        {
            value.Value is { } v ? Join(TestFormat.Number(v, value.Decimals), value.ResultUnit) : null, value.Status, value.Physicist
        }.Where(t => !string.IsNullOrWhiteSpace(t)));
        return Row(PastRowState.Ready, read.Remark, value);
    }

    private readonly record struct Read(PastResultValue? Value, string Remark = "", string? Problem = null, string? Choice = null, bool LeftOut = false);

    private static Read ReadResult(PastResultLine line, SuiteTest test, string? headerUnit, Questions questions)
    {
        static Read No(string problem) => new(null, Problem: problem);
        var remarks = new List<string>();
        double? value = null;
        var decimals = test.Decimals;
        string? unit = null, statusText = line.Status;

        if (line.Value is { } valueText)
        {
            if (PastResultText.StatusOf(valueText) is { } said)
            {
                // "Pass" in the value column is the result, not a value.
                if (statusText is not null && PastResultText.StatusOf(statusText) is { } also && also != said) return No($"The value says {said} and the result says {also}.");
                statusText ??= valueText;
            }
            else
            {
                if (PastResultText.Number(valueText, out var bad) is not { } number) return No(bad!);
                if (line.ResultUnit is not null && number.Tail is not null && !PastResultText.SameUnit(line.ResultUnit, number.Tail))
                    return No($"The value is in {number.Tail} and its unit says {line.ResultUnit}.");
                var tail = number.Tail;
                // "81.2 kVp Pass" is not split here: text that is not the test's unit is refused, never dropped.
                unit = line.ResultUnit ?? tail ?? headerUnit;
                if (test.IsChecklist) return No("This test is a checklist: it has pass or fail, not a value.");
                if (unit is null)
                {
                    if (!string.IsNullOrWhiteSpace(test.ResultUnit)) remarks.Add($"The source gives no unit; taken as {test.ResultUnit}.");
                }
                else if (!PastResultText.SameUnit(unit, test.ResultUnit))
                    return No(string.IsNullOrWhiteSpace(test.ResultUnit)
                        ? $"The value is in {unit}, and Olympus keeps this test without a unit."
                        : $"The value is in {unit}, and Olympus keeps this test in {test.ResultUnit}. Convert it first.");
                value = number.Value;
                decimals = number.Decimals;
            }
        }

        string status;
        if (statusText is null)
        {
            status = TestStatus.Recorded;
            remarks.Add("The source gives no pass or fail; kept as Recorded.");
        }
        else if (PastResultText.StatusOf(statusText) is { } known) status = known;
        else
        {
            var answer = questions.Ask(PastQuestionKind.Status, statusText.Norm(), statusText.Trim(), null, null);
            if (answer is null) return new Read(null, Choice: $"{ChooseText} what the result \"{statusText}\" means.");
            if (answer.Value is null) return new Read(null, LeftOut: true);
            status = answer.Value;
            remarks.Add($"Result as given: \"{statusText.Trim()}\".");
        }

        if (status == TestStatus.NotPerformed && value is not null) return No("The result says not performed, but the row has a value.");
        double? min = null, max = null;
        foreach (var (text, isMin) in new[] { (line.LimitMin, true), (line.LimitMax, false) })
        {
            if (text is null) continue;
            if (PastResultText.Number(text, out var bad) is not { } limit) return No($"{(isMin ? "Lower" : "Upper")} limit: {bad}");
            if (limit.Tail is not null && !PastResultText.SameUnit(limit.Tail, test.ResultUnit)) return No($"The {(isMin ? "lower" : "upper")} limit is in {limit.Tail}, not {test.ResultUnit.TextOr("the test's unit")}.");
            if (isMin) min = limit.Value; else max = limit.Value;
        }

        if (min > max) return No("The lower limit is above the upper limit.");
        var remark = string.Join(" ", remarks);
        var note = string.Join(" ", new[] { line.Note, remark }.Where(t => !string.IsNullOrWhiteSpace(t))).NullIfBlank();
        return new Read(new PastResultValue(null!, default, string.Empty, test, value, decimals, value is null ? null : test.ResultUnit ?? unit, status, min, max, note,
            line.Physicist, line.TestType, line.Overall), remark);
    }

    // ------------------------------------------------------------------ duplicates and grouping

    private void RefuseDuplicates(List<PastResultRow> rows)
    {
        var seen = new Dictionary<(int, DateTime, string), List<int>>();
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i] is not { State: PastRowState.Ready, Value: { } v } row) continue;
            if (StoredOf(v) is { } imported)
            {
                rows[i] = Refuse(row, imported ? $"Already imported: {v.Test.Name} of {v.Day.ToIsoDay()}." : $"Olympus already has a test of this day with {v.Test.Name}.");
                continue;
            }

            var key = (v.Unit.Id, v.Day, v.Test.Id.ToLowerInvariant());
            if (seen.TryGetValue(key, out var at)) at.Add(i);
            else seen[key] = new List<int> { i };
        }

        foreach (var same in seen.Values.Where(s => s.Count > 1))
        {
            var first = rows[same[0]].Value!;
            var differ = same.Select(i => rows[i].Value!).Any(v => v.Value != first.Value || v.Status != first.Status);
            foreach (var i in differ ? same : same.Skip(1))
                rows[i] = Refuse(rows[i], differ
                    ? $"Rows {string.Join(", ", same.Select(x => rows[x].Number))} give this test different results on one day. Keep one of them."
                    : $"The same result as row {rows[same[0]].Number}.");
        }
    }

    private static PastResultRow Refuse(PastResultRow row, string reason) => row with { State = PastRowState.Refused, Reason = reason, Value = null };

    /// <summary>Whether the unit has a result of the test on that day: true imported, false done in Olympus, null none.</summary>
    private bool? StoredOf(PastResultValue v)
    {
        if (!_stored.TryGetValue(v.Unit.Id, out var days))
        {
            days = new Dictionary<(DateTime, string), bool>();
            foreach (var r in _storedOf(v.Unit.Id)) days[(r.Day.Date, r.TestId.ToLowerInvariant())] = r.Imported;
            _stored[v.Unit.Id] = days;
        }

        foreach (var id in ResolvedSuite.IdSet(v.Test))
            if (days.TryGetValue((v.Day, id.ToLowerInvariant()), out var imported)) return imported;
        return null;
    }

    private static List<PastResultSession> Group(IEnumerable<PastResultRow> rows) =>
        rows.Where(r => r.Value is not null).Select(r => r.Value!).GroupBy(v => (v.Unit.Id, v.Day)).OrderBy(g => g.Key.Day).ThenBy(g => g.Key.Id)
            .Select(g => new PastResultSession(g.First().Unit, g.Key.Day, Given(g.Select(v => v.DayText))!, Given(g.Select(v => v.TestType)) ?? PastResultImports.DefaultTestType,
                Given(g.Select(v => v.Physicist)), OverallOf(g.Select(v => v.Overall)),
                OverallOf(g.Select(v => v.Overall)) is null ? Given(g.Select(v => v.Overall)) : null, g.ToList())).ToList();

    /// <summary>The different texts given, joined ("R. Moss; L. Ortiz"); null when none is.</summary>
    private static string? Given(IEnumerable<string?> texts) =>
        string.Join("; ", texts.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)).NullIfBlank();

    /// <summary>The overall result when the source gives one that Olympus knows and every row agrees; it is never worked out from the results.</summary>
    private static string? OverallOf(IEnumerable<string?> texts)
    {
        var given = texts.Where(t => !string.IsNullOrWhiteSpace(t)).Select(PastResultText.StatusOf).Distinct().ToList();
        return given is [TestStatus.Pass or TestStatus.Fail] ? given[0] : null;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Join(string? value, string? unit) => string.Join(" ", new[] { value, unit }.Where(t => !string.IsNullOrWhiteSpace(t)));

    // ------------------------------------------------------------------ choices

    /// <summary>Collects what the source names and Olympus can't place, with the answers given so far.</summary>
    private sealed class Questions(PastResultChoices choices)
    {
        private sealed class Asked
        {
            public required string Text { get; init; }
            public string? Where { get; init; }
            public HashSet<int> UnitIds { get; } = new();
            public int Rows { get; set; }
        }

        private readonly Dictionary<(PastQuestionKind Kind, string Key), Asked> _asked = new();

        /// <summary>The answer (its Value null: leave out), or null when there is none yet.</summary>
        public PastOption? Ask(PastQuestionKind kind, string key, string text, string? where, PastUnit? unit)
        {
            if (!_asked.TryGetValue((kind, key), out var asked)) _asked[(kind, key)] = asked = new Asked { Text = text, Where = where };
            asked.Rows++;
            if (unit is not null) asked.UnitIds.Add(unit.Id);
            return choices.Answers.TryGetValue((kind, key), out var value) ? new PastOption(value, string.Empty) : null;
        }

        public IReadOnlyList<PastQuestion> All(IReadOnlyList<PastUnit> units, PastResultPlanner planner)
        {
            var leaveOut = new PastOption(null, PastOption.LeaveOutLabel);
            return _asked.OrderBy(a => a.Key.Kind).ThenBy(a => a.Value.Text, StringComparer.CurrentCultureIgnoreCase).Select(a =>
            {
                IEnumerable<PastOption> options = a.Key.Kind switch
                {
                    PastQuestionKind.Unit => units.OrderBy(u => u.Label, StringComparer.CurrentCultureIgnoreCase)
                        .Select(u => new PastOption(u.Id.ToString(CultureInfo.InvariantCulture), u.Label)),
                    PastQuestionKind.Test => a.Value.UnitIds.SelectMany(id => planner.SuiteOf(id).Tests).DistinctBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
                        .Select(t => new PastOption(t.Id, string.IsNullOrWhiteSpace(t.ResultUnit) ? t.Name : $"{t.Name} ({t.ResultUnit})")),
                    _ => new[] { TestStatus.Pass, TestStatus.Fail, TestStatus.Recorded, TestStatus.NotPerformed }.Select(s => new PastOption(s, s))
                };
                return new PastQuestion(a.Key.Kind, a.Key.Key, a.Value.Text, a.Value.Where, a.Value.Rows, options.Prepend(leaveOut).ToList());
            }).ToList();
        }
    }
}
