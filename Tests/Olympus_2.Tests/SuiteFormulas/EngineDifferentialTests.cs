using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Suite = Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>
/// The proof before deletion (Stage B spec §2.5): every formula in the formula-language guide's examples and every
/// seeded formula was evaluated by the old engine (since deleted) and is evaluated by the suite engine
/// (<c>Models/Testing/Suites/Formulas</c>) over seeded random readings and targets (all positive), and the two must
/// give equal values (1e-9) and equal problem / no-problem outcomes.
/// <para>
/// Listed exceptions (spec §2.5): (1) <c>linearity</c> and <c>percenterror</c> with a list target are new in the suite
/// engine (the harness does not reach them: a list target in the guide's examples, <c>linearity({output}, {mas})</c> in
/// multi mode, was already handled by the old engine, so that comparison is a real one); (2) cross-test Not performed
/// propagation: the suite rule wins, and the harness only ever gives other tests a result, never Not performed;
/// (3) a sum or product up to bare <c>n</c> that reads <c>{x.i}</c> of an input with another reading count is E312.
/// </para>
/// <para>
/// Avoiding the <c>n</c> divergence by construction: the harness gives its scopes the inputs in the order the formula
/// first uses them, and every multi-reading input the same number of readings.
/// </para>
/// <para>
/// Seeded formulas run with single-reading inputs only: they come from the Stage A mapper, where a bare <c>{x}</c> is the
/// reading, while the old engine treats a bare <c>{x}</c> over several readings as a list that cannot be used as a number.
/// The guide's examples run with both single-reading and multi-reading inputs.
/// </para>
/// <para>
/// The old engine's outputs come from the frozen JSON fixture <c>Fixtures/formula-differential.json</c>, not from a live
/// run: only <see cref="OldEngineOutput"/> reads it, and the cases are plain data (<see cref="CaseData"/>). The old engine
/// no longer exists. The fixture's writer made two translations that are not recorded in the fixture: the outputs of
/// <c>mean(</c> were produced via <c>avg(</c> (the old engine's name), and the outputs of a top-level
/// <c>worst(a, b, …)</c> were produced term by term; ten seeded formulas depend on them.
/// </para>
/// </summary>
public class EngineDifferentialTests
{
    private const int Seed = 20261109;
    private const int TrialsPerFormula = 25;
    private const int MultiReadings = 4;
    private const string Single = "single";
    private const string Multi = "multi";
    private const string FixtureFileName = "formula-differential.json";

    /// <summary>PENDING LIST: formulas that are expected to disagree, each with the reason. A formula on the list is skipped.
    /// It is empty: every formula must agree.</summary>
    private static readonly Dictionary<string, string> Pending = new(StringComparer.Ordinal)
    {
        ["max({data.kvpRun.exposures.abserr})"] = "page variable: no old-engine value",
        ["{data.kvpRun.temp}"] = "page variable: no old-engine value",
        ["{data.kvpRun.exposures.kv1.1}"] = "page variable: no old-engine value",
        ["{data.kvpRun.exposures.kv1.2}"] = "page variable: no old-engine value",
        ["mean({data.kvpRun.exposures.kv1})"] = "page variable: no old-engine value",
        ["cases(1 \"if\" {data.kvpRun.exposures.filter.1} = \"None\", 2 \"otherwise\")"] = "page variable: no old-engine value",
        ["{data.kvpRun.exposures.filter.1} != \"None\""] = "page variable: no old-engine value",
        ["{row.mean}"] = "page variable: no old-engine value",
    };

    /// <summary>Modalities added after the fixture was frozen: no old-engine outputs exist for their protocols.</summary>
    private static readonly string[] AddedAfterTheFreeze =
    {
        Modalities.XRayCabinet, Modalities.DentalIntraoral, Modalities.DentalPanoramic, Modalities.DentalCBCT, Modalities.DEXA
    };

    private static readonly Regex Variable = new(@"\{([^{}]+)\}", RegexOptions.CultureInvariant);

    private static readonly JsonSerializerOptions FixtureJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static readonly Lazy<IReadOnlyDictionary<(string Formula, string Mode, int Trial), (double? Value, bool Problem)>> FixtureLookup = new(LoadFixture);

    // ------------------------------------------------------------------ the formulas

    private static IReadOnlyList<string> GuideFormulas() =>
        Suite.FormulaGuide.Examples.Distinct(StringComparer.Ordinal).ToList();

    private static IReadOnlyList<string> SeededFormulas()
    {
        var found = new List<string>();
        // The fixture was frozen from the old engine, which never ran the protocols of modalities added later (cabinet,
        // dental, DEXA): their formulas have no old-engine value to compare with.
        foreach (var modality in Modalities.All.Except(AddedAfterTheFreeze))
        {
            var mapped = LegacyProtocolMapper.Map(TestProtocolService.Default(modality)!);
            Assert.Null(mapped.FailureReason);
            foreach (var test in mapped.Definition!.Tests)
                if (!test.IsChecklist && !string.IsNullOrWhiteSpace(test.Formula)) found.Add(test.Formula!);
        }

        return found.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Every (formula, mode) the harness runs, without the pending formulas.</summary>
    public static IEnumerable<object[]> Cases()
    {
        var guide = GuideFormulas();
        var seeded = SeededFormulas();
        foreach (var formula in guide)
        {
            if (Pending.ContainsKey(formula)) continue;
            yield return new object[] { formula, Single };
            yield return new object[] { formula, Multi };
        }

        foreach (var formula in seeded)
        {
            if (Pending.ContainsKey(formula) || guide.Contains(formula, StringComparer.Ordinal)) continue;
            yield return new object[] { formula, Single };
        }
    }

    // ------------------------------------------------------------------ the data a case runs on (plain data)

    /// <summary>One input of a case: its readings (one in single mode) and its target.</summary>
    internal sealed record InputData(string Id, double[] Readings, double Target);

    /// <summary>Everything one evaluation reads; unit attribute values are a double, a bool or a string.</summary>
    internal sealed record CaseData(
        string Mode,
        IReadOnlyList<InputData> Inputs,
        IReadOnlyDictionary<string, object> Unit,
        IReadOnlyDictionary<string, double> TestResults)
    {
        public override string ToString() =>
            $"{Mode}: " + string.Join("; ", Inputs.Select(i =>
                $"{i.Id} = [{string.Join(", ", i.Readings.Select(R))}] target {R(i.Target)}")) +
            (Unit.Count > 0 ? "; unit " + string.Join(", ", Unit.Select(u => $"{u.Key}={Convert.ToString(u.Value, CultureInfo.InvariantCulture)}")) : "") +
            (TestResults.Count > 0 ? "; tests " + string.Join(", ", TestResults.Select(t => $"{t.Key}={R(t.Value)}")) : "");
    }

    /// <summary>One line of the fixture: the old engine's value (or null) and problem for one formula, mode and trial.</summary>
    internal sealed record FormulaFixtureRecord(string Formula, string Mode, int Trial, double? Value, bool Problem);

    private static string R(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static int StableHash(string text)
    {
        unchecked
        {
            var hash = (int)2166136261;
            foreach (var c in text) hash = (hash ^ c) * 16777619;
            return hash;
        }
    }

    /// <summary>Builds the plain-data case: inputs in the formula's order of first use, equal reading counts.</summary>
    private static CaseData BuildCase(string formula, string mode, Random rng)
    {
        var inputs = new List<InputData>();
        var unit = new Dictionary<string, object>(StringComparer.Ordinal);
        var tests = new Dictionary<string, double>(StringComparer.Ordinal);
        var count = mode == Multi ? MultiReadings : 1;

        foreach (Match match in Variable.Matches(formula))
        {
            var parts = match.Groups[1].Value.Split('.');
            var first = parts[0];
            if (first == "const" || first == "result") continue;
            if (first == "test" && parts.Length > 1)
            {
                if (!tests.ContainsKey(parts[1])) tests[parts[1]] = Positive(rng);
            }
            else if (first == "unit" && parts.Length > 1)
            {
                if (!unit.ContainsKey(parts[1]))
                    unit[parts[1]] = parts[1] switch
                    {
                        "make" => "GE",
                        var k when k.StartsWith("has", StringComparison.Ordinal) => rng.NextDouble() < 0.5,
                        _ => (object)Positive(rng)
                    };
            }
            else if (!inputs.Any(i => i.Id == first))
            {
                inputs.Add(new InputData(first, Enumerable.Range(0, count).Select(_ => Positive(rng)).ToArray(), Positive(rng)));
            }
        }

        return new CaseData(mode, inputs, unit, tests);
    }

    private static double Positive(Random rng) => Math.Round(0.5 + rng.NextDouble() * 99.5, 6);

    // ------------------------------------------------------------------ the two engines

    /// <summary>
    /// The old engine's (value, problem) for one case, read from the fixture. A case with no fixture record fails the
    /// test and names the formula.
    /// </summary>
    private static (double? Value, bool Problem) OldEngineOutput(string formula, string mode, int trial)
    {
        if (!FixtureLookup.Value.TryGetValue((formula, mode, trial), out var output))
            Assert.Fail($"No fixture record for \"{formula}\" ({mode}, trial {trial}). Regenerate Fixtures/{FixtureFileName}.");
        return output;
    }

    /// <summary>Reads the fixture file from the test output folder; a missing or malformed file fails the run.</summary>
    private static IReadOnlyDictionary<(string Formula, string Mode, int Trial), (double? Value, bool Problem)> LoadFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", FixtureFileName);
        var records = JsonSerializer.Deserialize<List<FormulaFixtureRecord>>(File.ReadAllText(path), FixtureJson)
                      ?? new List<FormulaFixtureRecord>();
        var lookup = new Dictionary<(string Formula, string Mode, int Trial), (double? Value, bool Problem)>();
        foreach (var record in records)
            if (!lookup.TryAdd((record.Formula, record.Mode, record.Trial), (record.Value, record.Problem)))
                throw new InvalidDataException($"Duplicate fixture record for \"{record.Formula}\" ({record.Mode}, trial {record.Trial}).");
        return lookup;
    }

    private static (double? Value, bool Problem) RunSuiteEngine(string formula, CaseData data)
    {
        var scope = new Suite.FormulaScope();
        scope.Constants["pi"] = Math.PI;
        scope.Constants["e"] = Math.E;
        foreach (var input in data.Inputs)
        {
            scope.Inputs[input.Id] = data.Mode == Multi
                ? new Suite.InputSlot(input.Id, "Input " + input.Id, input.Readings.Select(r => (double?)r).ToList(), input.Target, "n")
                : new Suite.InputSlot(input.Id, "Input " + input.Id, input.Readings[0], input.Target);
        }

        foreach (var (id, result) in data.TestResults)
            scope.Tests[id] = new Suite.TestOutcome(id, Suite.OutcomeState.Value, result);
        foreach (var (key, value) in data.Unit)
            scope.Unit[key] = new Suite.UnitAttributeValue(key, value switch
            {
                double d => Suite.FormulaValue.Of(d),
                bool b => Suite.FormulaValue.Of(b),
                _ => Suite.FormulaValue.Of((string)value)
            });

        var evaluated = Suite.FormulaEvaluator.Evaluate(formula, scope);
        if (!evaluated.Ok) return (null, true);
        var v = evaluated.Value!.Value;
        if (v.IsBoolean) return (v.Boolean ? 1 : 0, false);
        if (v.IsNumber) return (v.Number, false);
        if (v.IsList) return v.List.Count == 1 ? (v.List[0], false) : (null, true);
        return (null, false);
    }

    private static bool Agree((double? Value, bool Problem) old, (double? Value, bool Problem) now)
    {
        if (old.Problem || now.Problem) return old.Problem && now.Problem;
        if (old.Value is null || now.Value is null) return old.Value is null && now.Value is null;
        return Math.Abs(old.Value.Value - now.Value.Value) <= 1e-9 * Math.Max(1, Math.Abs(old.Value.Value));
    }

    private static string Show((double? Value, bool Problem) r) => r.Problem ? "problem" : r.Value is { } v ? R(v) : "no number";

    // ------------------------------------------------------------------ the tests

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_suite_engine_computes_what_the_old_engine_computed(string formula, string mode)
    {
        var rng = new Random(Seed ^ StableHash(formula + "|" + mode));
        var failures = new StringBuilder();
        for (var trial = 0; trial < TrialsPerFormula; trial++)
        {
            var data = BuildCase(formula, mode, rng);
            var old = OldEngineOutput(formula, mode, trial);
            var now = RunSuiteEngine(formula, data);
            if (!Agree(old, now))
                failures.AppendLine($"  trial {trial}: old engine {Show(old)}, suite engine {Show(now)} for {data}");
        }

        Assert.True(failures.Length == 0, $"Engines disagree on \"{formula}\" ({mode}):{Environment.NewLine}{failures}");
    }

    [Fact]
    public void The_pending_list_holds_only_formulas_the_harness_finds()
    {
        var found = new HashSet<string>(GuideFormulas().Concat(SeededFormulas()), StringComparer.Ordinal);
        var stale = Pending.Keys.Where(f => !found.Contains(f)).ToList();
        Assert.True(stale.Count == 0, "Stale pending entries (not in the guide's examples or the seeded formulas): " +
                                      string.Join(" | ", stale));
    }

    [Fact]
    public void The_harness_covers_the_guide_examples_and_the_seeded_formulas()
    {
        Assert.NotEmpty(GuideFormulas());
        Assert.NotEmpty(SeededFormulas());
        Assert.NotEmpty(Cases());
    }
}
