using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Formulas;
using Old = Olympus_2.Models.Testing.Formulas;
using Suite = Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>
/// The proof before deletion (Stage B spec §2.5): every formula in the formula-language guide's examples and every
/// seeded formula is evaluated by the old engine (<c>Models/Testing/Formulas</c>) and by the suite engine
/// (<c>Models/Testing/Suites/Formulas</c>) over seeded random readings and targets (all positive), and the two must
/// give equal values (1e-9) and equal problem / no-problem outcomes.
/// <para>
/// Listed exceptions (spec §2.5), none of which the harness can reach: (1) <c>linearity</c> and <c>percenterror</c> with
/// a list target are new in the suite engine, the old engine has only a number target; (2) cross-test Not performed
/// propagation: the suite rule wins, and the harness only ever gives other tests a result, never Not performed.
/// </para>
/// <para>
/// Avoiding the <c>n</c> divergence by construction: the engines may disagree on bare <c>n</c> in sum / product when a
/// test has several multi-reading inputs of different lengths. The harness therefore gives its scopes the inputs in the
/// order the formula first uses them, and every multi-reading input the same number of readings.
/// </para>
/// <para>
/// Seeded formulas run with single-reading inputs only: they come from the Stage A mapper, where a bare <c>{x}</c> is the
/// reading, while the old engine treats a bare <c>{x}</c> over several readings as a list that cannot be used as a number.
/// The guide's examples run with both single-reading and multi-reading inputs.
/// </para>
/// <para>
/// Later this class reads the old engine's outputs from a JSON fixture instead of running the old engine: only
/// <see cref="RunOldEngine"/> touches it, and the cases are plain data (<see cref="CaseData"/>).
/// </para>
/// </summary>
public class EngineDifferentialTests
{
    private const int Seed = 20261109;
    private const int TrialsPerFormula = 25;
    private const int MultiReadings = 4;
    private const string Single = "single";
    private const string Multi = "multi";

    /// <summary>
    /// PENDING LIST: formulas that are expected to disagree for now, each with the reason. A formula on the list is
    /// skipped. The suite engine gets the rest of the language in the next two waves; the lead empties this list
    /// (make it <c>new()</c>) when the engine is complete, and then every formula must agree.
    /// </summary>
    private static readonly Dictionary<string, string> Pending = new(StringComparer.Ordinal)
    {
        ["cases(3 \"if\" {unit.kvpMax} > 125, 2.5 \"otherwise\")"] = "cases, text and {unit.key} are not in the suite engine yet",
        ["{unit.hasTomo}"] = "{unit.key} is not in the suite engine yet",
        ["{unit.kvpMax} >= 125 and {unit.make} != \"Siemens\""] = "{unit.key} and text comparison are not in the suite engine yet",
        ["percenterror({kvp80}, {kvp80.target})"] = "percenterror is not in the suite engine yet",
        ["{exposure.cov} times 100"] = "the .cov input property is not in the suite engine yet",
        ["sqrt(sum_(i=1)^({exposure.count}) ({exposure.i} - {exposure.average})^2 / ({exposure.count} - 1)) / {exposure.average} times 100"] =
            "sum_ big operator, .count and .i are not in the suite engine yet",
        ["halfvalue({thickness}, {reading})"] = "halfvalue is not in the suite engine yet",
        ["linearity({mas}, {mas.target})"] = "linearity is not in the suite engine yet",
        ["{misalignment.worst}"] = "the .worst input property is not in the suite engine yet",
        ["({test.output.result} - {unit.expectedOutput}) / {unit.expectedOutput} times 100"] = "{unit.key} is not in the suite engine yet",
        ["cases({dose.max} \"if\" {unit.make} = \"GE\", {dose.average} \"otherwise\")"] = "cases, text, .max and {unit.key} are not in the suite engine yet"
    };

    private static readonly Regex Variable = new(@"\{([^{}]+)\}", RegexOptions.CultureInvariant);

    // ------------------------------------------------------------------ the formulas

    private static IReadOnlyList<string> GuideFormulas() =>
        Old.FormulaGuide.Examples.Distinct(StringComparer.Ordinal).ToList();

    private static IReadOnlyList<string> SeededFormulas()
    {
        var found = new List<string>();
        foreach (var modality in Modalities.All)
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
    /// The only place the old engine runs: a formula and the scope inputs in, (value, problem) out. A true/false result
    /// is 1 or 0. A later task replaces the body with a read from a JSON fixture.
    /// <para>
    /// Two translations, because the seeded formulas were written for the suite engine: <c>mean(</c> is the old
    /// <c>avg(</c> (the same function, spec §2.2), and a top-level <c>worst(a, b, …)</c> over several arguments is
    /// the term of largest magnitude, since the old <c>worst</c> takes one list.
    /// </para>
    /// </summary>
    private static (double? Value, bool Problem) RunOldEngine(string formula, CaseData data)
    {
        var scope = FakeScope.Standard();
        foreach (var input in data.Inputs) scope.WithInput(input.Id, input.Target, input.Readings);
        foreach (var (id, result) in data.TestResults) scope.WithResult(id, result);
        foreach (var (key, value) in data.Unit)
            scope.WithAttribute(key, value switch
            {
                double d => new Old.NumberValue(d),
                bool b => new Old.BoolValue(b),
                _ => new Old.TextValue((string)value)
            });
        return RunOldTranslated(formula, scope);
    }

    private static (double? Value, bool Problem) RunOldTranslated(string formula, FakeScope scope)
    {
        var arguments = TopLevelWorstArguments(formula.Trim());
        if (arguments is not null)
        {
            double? worst = null;
            foreach (var argument in arguments)
            {
                var (value, problem) = RunOldTranslated(argument, scope);
                if (problem || value is null) return (null, true);
                if (worst is null || Math.Abs(value.Value) > Math.Abs(worst.Value)) worst = value;
            }

            return (worst, false);
        }

        var text = Regex.Replace(formula, @"\bmean\(", "avg(");
        var result = Old.FormulaEvaluator.Evaluate(text, scope);
        if (!result.Ok) return (null, true);
        return result.Value switch
        {
            Old.NumberValue n => (n.Value, false),
            Old.BoolValue b => (b.Value ? 1 : 0, false),
            Old.ListValue { Values.Count: 1 } l => (l.Values[0], false),
            Old.ListValue => (null, true),
            _ => (null, false)
        };
    }

    /// <summary>The arguments of a formula that is exactly <c>worst(a, b, …)</c> with two or more arguments, else null.</summary>
    private static List<string>? TopLevelWorstArguments(string formula)
    {
        if (!formula.StartsWith("worst(", StringComparison.Ordinal) || !formula.EndsWith(')')) return null;
        var depth = 0;
        var start = "worst(".Length;
        var arguments = new List<string>();
        for (var i = start - 1; i < formula.Length; i++)
        {
            var c = formula[i];
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0 && i != formula.Length - 1) return null;   // the call closes early: not one worst(…)
            }
            else if (c == ',' && depth == 1)
            {
                arguments.Add(formula[start..i]);
                start = i + 1;
            }
        }

        arguments.Add(formula[start..^1]);
        return arguments.Count > 1 ? arguments : null;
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
            var old = RunOldEngine(formula, data);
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
