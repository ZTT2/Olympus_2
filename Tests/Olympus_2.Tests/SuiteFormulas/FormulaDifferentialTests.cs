using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing.Suites;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>
/// The gate for wiring the start-up seed (board Q8): every shipped test, as mapped by
/// <see cref="LegacyProtocolMapper"/>, evaluated by the formula engine must agree with the old
/// <see cref="TestEvaluator"/> on seeded random readings.
/// <para>
/// Accepted differences (none of them is reachable with positive readings and targets, which is all the generator
/// produces; each has its own test below):
/// (1) the <c>Detail</c> text of <c>value</c> (several inputs, "Average of N readings"), <c>cov</c> ("Mean …, SD …")
/// and <c>linearity</c> ("Per unit: …") tests is empty, and the wording of Incomplete reasons differs;
/// (2) <c>cov</c> with a mean below 1e-12 but not zero: old Incomplete, new a value;
/// (3) <c>linearity</c> with a target of zero or less: old Incomplete (a zero target is E302 now, so Incomplete too);
/// (4) <c>linearity</c> with max + min of the per-unit readings equal to 0: old value 0, new Incomplete (E302);
/// (5) a reading that is not finite (<c>NaN</c>, <c>Infinity</c>, <c>1e400</c>): old Fail, new Incomplete (E305).
/// </para>
/// </summary>
public class FormulaDifferentialTests
{
    private const int ReadingsPerTest = 200;
    private const int Seed = 20261108;

    private static string Invariant(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static Dictionary<string, string?> RandomValues(TestDefinition test, Random rng)
    {
        var values = new Dictionary<string, string?>();
        foreach (var input in test.Inputs)
        {
            if (test.IsChecklist)
            {
                var pick = rng.NextDouble();
                if (pick < 0.12) continue;                                   // not answered
                values[input.Id] = pick < 0.17 ? "" : pick < 0.25 ? TestStatus.ItemFail : pick < 0.4 ? TestStatus.ItemNotApplicable : TestStatus.ItemPass;
                continue;
            }

            var roll = rng.NextDouble();
            if (roll < 0.05) continue;                                       // reading missing
            if (roll < 0.07)
            {
                values[input.Id] = "abc";                                    // not a number
                continue;
            }

            var spread = rng.NextDouble() < 0.3 ? 0.6 : 0.08;
            double reading = input.Nominal is { } n && n != 0
                ? n * (1 + (rng.NextDouble() * 2 - 1) * spread)
                : 0.01 + rng.NextDouble() * 100;
            values[input.Id] = Invariant(reading);
            if (input.Nominal is { } nominal && nominal > 0 && rng.NextDouble() < 0.25)
                values[TestEvaluator.TargetKey(input.Id)] = Invariant(nominal * (1 + (rng.NextDouble() * 2 - 1) * 0.1));
        }

        return values;
    }

    private static bool Close(double? a, double? b) =>
        a is null ? b is null : b is { } y && Math.Abs(a.Value - y) <= 1e-9 * Math.Max(1, Math.Abs(a.Value));

    [Fact]
    public void Every_shipped_test_agrees_with_the_old_evaluator_on_seeded_random_readings()
    {
        var rng = new Random(Seed);
        var compared = 0;
        var tests = 0;
        var files = 0;
        var statuses = new HashSet<string>();
        var problems = new List<string>();

        foreach (var modality in Modalities.All)
        {
            var protocol = TestProtocolService.Default(modality)!;
            var mapped = LegacyProtocolMapper.Map(protocol);
            Assert.Null(mapped.FailureReason);
            files++;

            for (var t = 0; t < protocol.Tests.Count; t++)
            {
                var old = protocol.Tests[t];
                var suiteTest = mapped.Definition!.Tests[t];
                Assert.Equal(old.Id, suiteTest.Id);
                tests++;

                for (var k = 0; k < ReadingsPerTest; k++)
                {
                    var values = RandomValues(old, rng);
                    var notPerformed = rng.NextDouble() < 0.03;
                    var expected = TestEvaluator.Evaluate(old, values, notPerformed);
                    var actual = SuiteTestEvaluator.Evaluate(suiteTest, values, NoConstants, null, notPerformed);
                    compared++;
                    statuses.Add(actual.Evaluation.Status);

                    var label = $"{modality}/{old.Id}/{old.Method} #{k}";
                    if (expected.Status != actual.Evaluation.Status)
                        problems.Add($"{label}: status {expected.Status} vs {actual.Evaluation.Status} ({actual.Evaluation.Detail})");
                    else if (!Close(expected.Value, actual.Evaluation.Value))
                        problems.Add($"{label}: value {expected.Value} vs {actual.Evaluation.Value}");
                    else if (expected.Status is TestStatus.Pass or TestStatus.Fail && !old.IsChecklist)
                    {
                        if (actual.LimitMin != old.Limits?.Min || actual.LimitMax != old.Limits?.Max)
                            problems.Add($"{label}: stored limits {actual.LimitMin}..{actual.LimitMax}");
                        if (actual.StoredValue != Math.Round(expected.Value!.Value, Math.Clamp(old.Decimals + 2, 0, 8)))
                            problems.Add($"{label}: stored value {actual.StoredValue}");
                    }

                    var detailIsComparable = old.IsChecklist || TestMethods.Is(old.Method, TestMethods.PercentError) || TestMethods.Is(old.Method, TestMethods.Deviation);
                    if (detailIsComparable && expected.Status is TestStatus.Pass or TestStatus.Fail && expected.Detail != actual.Evaluation.Detail)
                        problems.Add($"{label}: detail \"{expected.Detail}\" vs \"{actual.Evaluation.Detail}\"");
                }
            }
        }

        Assert.Empty(problems.Take(20));
        Assert.Equal(Modalities.All.Length, files);
        Assert.Equal(Modalities.All.Sum(m => TestProtocolService.Default(m)!.Tests.Count), tests);
        Assert.Equal(126 * ReadingsPerTest, compared);
        Assert.Contains(TestStatus.Pass, statuses);
        Assert.Contains(TestStatus.Fail, statuses);
        Assert.Contains(TestStatus.Incomplete, statuses);
        Assert.Contains(TestStatus.NotPerformed, statuses);
    }

    // ------------------------------------------------------------------ the accepted differences, written down

    private static (TestDefinition Old, SuiteTest New) Pair(string method, double? max, params (string Id, double? Nominal)[] inputs)
    {
        var old = new TestDefinition
        {
            Id = "t", Name = "T", Method = method, Decimals = 3, Limits = new TestLimits { Max = max },
            Inputs = inputs.Select(i => new TestInput { Id = i.Id, Label = "Input " + i.Id, Nominal = i.Nominal }).ToList()
        };
        var protocol = new TestProtocol { UnitType = Modalities.CT, Name = "Sample", Tests = { old } };
        return (old, LegacyProtocolMapper.Map(protocol).Definition!.Tests[0]);
    }

    [Fact]
    public void Accepted_difference_detail_text_of_value_cov_and_linearity()
    {
        var (value, valueNew) = Pair(TestMethods.Value, null, ("a", null), ("b", null), ("c", null));
        var values = V("a=1", "b=2", "c=3");
        Assert.Equal("Average of 3 readings", TestEvaluator.Evaluate(value, values).Detail);
        Assert.Empty(SuiteTestEvaluator.Evaluate(valueNew, values, NoConstants).Evaluation.Detail);

        var (cov, covNew) = Pair(TestMethods.Cov, null, ("a", 1), ("b", 1));
        Assert.StartsWith("Mean ", TestEvaluator.Evaluate(cov, V("a=1", "b=2")).Detail);
        Assert.Empty(SuiteTestEvaluator.Evaluate(covNew, V("a=1", "b=2"), NoConstants).Evaluation.Detail);

        var (lin, linNew) = Pair(TestMethods.Linearity, null, ("a", 10), ("b", 20));
        Assert.StartsWith("Per unit: ", TestEvaluator.Evaluate(lin, V("a=1", "b=2.1")).Detail);
        Assert.Empty(SuiteTestEvaluator.Evaluate(linNew, V("a=1", "b=2.1"), NoConstants).Evaluation.Detail);
    }

    [Fact]
    public void Accepted_difference_cov_with_a_mean_below_1e_minus_12()
    {
        var (old, mapped) = Pair(TestMethods.Cov, 1, ("a", 1), ("b", 1));
        var values = V("a=1E-13", "b=3E-13");
        Assert.Equal(TestStatus.Incomplete, TestEvaluator.Evaluate(old, values).Status);
        Assert.NotEqual(TestStatus.Incomplete, SuiteTestEvaluator.Evaluate(mapped, values, NoConstants).Evaluation.Status);
        // A mean of exactly zero is Incomplete in both.
        var zero = V("a=-1", "b=1");
        Assert.Equal(TestStatus.Incomplete, TestEvaluator.Evaluate(old, zero).Status);
        Assert.Equal(TestStatus.Incomplete, SuiteTestEvaluator.Evaluate(mapped, zero, NoConstants).Evaluation.Status);
    }

    [Fact]
    public void Accepted_difference_linearity_with_a_negative_target_and_with_opposite_readings()
    {
        var (old, mapped) = Pair(TestMethods.Linearity, 5, ("a", 10), ("b", 20));
        var negative = V("a=1", "b=2", "b:target=-40");
        Assert.Equal(TestStatus.Incomplete, TestEvaluator.Evaluate(old, negative).Status);
        Assert.NotEqual(TestStatus.Incomplete, SuiteTestEvaluator.Evaluate(mapped, negative, NoConstants).Evaluation.Status);

        var zeroTarget = V("a=1", "b=2", "b:target=0");
        Assert.Equal(TestStatus.Incomplete, TestEvaluator.Evaluate(old, zeroTarget).Status);
        Assert.Equal(TestStatus.Incomplete, SuiteTestEvaluator.Evaluate(mapped, zeroTarget, NoConstants).Evaluation.Status);

        var opposite = V("a=1", "b=-2");
        Assert.Equal(0, TestEvaluator.Evaluate(old, opposite).Value);
        Assert.Equal("E302", SuiteTestEvaluator.Evaluate(mapped, opposite, NoConstants).Error!.Code);
    }

    [Fact]
    public void Accepted_difference_a_reading_that_is_not_finite()
    {
        var (old, mapped) = Pair(TestMethods.Value, 5, ("a", null));
        foreach (var reading in new[] { "NaN", "Infinity", "1e400" })
        {
            var values = V("a=" + reading);
            Assert.Equal(TestStatus.Fail, TestEvaluator.Evaluate(old, values).Status);
            var result = SuiteTestEvaluator.Evaluate(mapped, values, NoConstants);
            Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
            Assert.Equal("E305", result.Error!.Code);
        }
    }

    // ------------------------------------------------------------------ cross-test differential

    private enum Shape { Times, Plus, Frac, SqrtAbs, Spread }

    [Fact]
    public void Generated_cross_test_suites_match_direct_computation()
    {
        var rng = new Random(Seed + 1);
        const int cases = 400;
        var seen = new HashSet<(Shape, string)>();

        for (var i = 0; i < cases; i++)
        {
            var method = new[] { TestMethods.Value, TestMethods.PercentError, TestMethods.Deviation }[rng.Next(3)];
            var count = rng.Next(1, 4);
            var ids = Enumerable.Range(1, count).Select(n => "p" + n).ToList();
            var a = T("a", LegacyProtocolMapper.Formula(method, ids), string.Join(",", ids), decimals: rng.Next(0, 5));
            var nominals = ids.Select(_ => Math.Round(10 + rng.NextDouble() * 90, 1)).ToList();
            for (var n = 0; n < count; n++) a.Inputs[n].Nominal = nominals[n];
            var measured = nominals.Select(nominal => Math.Round(nominal * (1 + (rng.NextDouble() * 2 - 1) * 0.3), 3)).ToList();

            double raw = method switch
            {
                TestMethods.Value => measured.Average(),
                TestMethods.PercentError => measured.Select((m, n) => (m - nominals[n]) / nominals[n] * 100).MaxBy(x => Math.Abs(x)),
                _ => measured.Select((m, n) => m - nominals[n]).MaxBy(x => Math.Abs(x))
            };
            var stored = Math.Round(raw, Math.Clamp(a.Decimals + 2, 0, 8), MidpointRounding.ToEven);

            var shape = (Shape)rng.Next(5);
            var y = Math.Round(0.5 + rng.NextDouble() * 5, 2);
            var k = Math.Round(0.5 + rng.NextDouble() * 4, 2);
            var (formula, direct) = shape switch
            {
                Shape.Times => ($"{{test.a.result}} times {Invariant(k)}", stored * k),
                Shape.Plus => ("{test.a.result} + {y}", stored + y),
                Shape.Frac => ("frac({test.a.result}, {y})", stored / y),
                Shape.SqrtAbs => ("sqrt(abs({test.a.result}))", Math.Sqrt(Math.Abs(stored))),
                _ => ("max({test.a.result}, {y}) - min({test.a.result}, {y})", Math.Max(stored, y) - Math.Min(stored, y))
            };

            var db = rng.Next(0, 4);
            var limit = Math.Round(direct + (rng.NextDouble() * 2 - 1) * 0.5, 2);
            var b = T("b", formula, "y", db, max: Invariant(limit));
            var compared = Math.Round(direct, db, MidpointRounding.ToEven);
            var expectedStatus = compared <= limit + 1e-9 ? TestStatus.Pass : TestStatus.Fail;

            var suite = rng.Next(2) == 0 ? new[] { a, b } : new[] { b, a };
            var results = RunSuite(suite, new Dictionary<string, string[]>
            {
                ["a"] = ids.Select((id, n) => id + "=" + Invariant(measured[n])).ToArray(),
                ["b"] = new[] { "y=" + Invariant(y) }
            });

            Assert.Equal(stored, results["a"].StoredValue!.Value, 9);
            Assert.Equal(direct, results["b"].Evaluation.Value!.Value, 9);
            Assert.Equal(expectedStatus, results["b"].Evaluation.Status);
            seen.Add((shape, expectedStatus));
        }

        // Both outcomes were produced for each shape of dependant.
        Assert.Equal(10, seen.Count);
    }
}
