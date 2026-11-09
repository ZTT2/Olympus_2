using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing.Suites;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>Worked quality-control calculations with hand-checked values (spec §9 Step 3).</summary>
public class KnownQcValueTests
{
    private static SuiteTest Mapped(string method, int decimals, string? min, string? max, params (string Id, double? Nominal)[] inputs)
    {
        var test = T("t", LegacyProtocolMapper.Formula(method, inputs.Select(i => i.Id).ToList()), string.Join(",", inputs.Select(i => i.Id)), decimals, min, max);
        for (var i = 0; i < inputs.Length; i++) test.Inputs[i].Nominal = inputs[i].Nominal;
        return test;
    }

    [Fact]
    public void Kvp_accuracy_is_the_percentage_error_against_the_set_value()
    {
        var test = Mapped(TestMethods.PercentError, 1, "-5", "5", ("kv80", 80));
        var pass = Run(test, "kv80=82");
        Assert.Equal(2.5, pass.Evaluation.Value!.Value, 9);
        Assert.Equal("Pass", pass.Evaluation.Status);

        var fail = Run(test, "kv80=85.1");
        Assert.Equal(6.375, fail.Evaluation.Value!.Value, 9);
        Assert.Equal("Fail", fail.Evaluation.Status);
        Assert.Equal(6.375, fail.StoredValue);   // 6.375 has three decimals: d + 2 = 3
    }

    [Fact]
    public void Kvp_accuracy_over_several_settings_reports_the_worst_error_and_its_input()
    {
        var test = Mapped(TestMethods.PercentError, 1, "-5", "5", ("kv60", 60), ("kv80", 80), ("kv100", 100));
        var result = Run(test, "kv60=61", "kv80=76", "kv100=101");
        Assert.Equal(-5, result.Evaluation.Value!.Value, 9);
        Assert.Equal("Worst: Reading kv80", result.Evaluation.Detail);
        Assert.Equal("Pass", result.Evaluation.Status);   // exactly -5 is inside the limit
    }

    [Fact]
    public void Half_value_layer_by_logarithmic_interpolation()
    {
        // Air kerma e0 with no filter; e1 and e2 behind t1 and t2 millimetres of aluminium, e1 > e0 / 2 > e2.
        const string formula = "({const.t1} times ln(2 {e2} / {e0}) - {const.t2} times ln(2 {e1} / {e0})) / ln({e2} / {e1})";
        var test = T("hvl", formula, "e0,e1,e2", decimals: 2, min: "2.3");
        var constants = new[] { new SuiteConstant { Id = "t1", Value = 2 }, new SuiteConstant { Id = "t2", Value = 3 } };
        var result = SuiteTestEvaluator.Evaluate(test, V("e0=10", "e1=6", "e2=4"), constants);
        var expected = (2 * Math.Log(2 * 4.0 / 10) - 3 * Math.Log(2 * 6.0 / 10)) / Math.Log(4.0 / 6);
        Assert.Equal(expected, result.Evaluation.Value!.Value, 9);
        Assert.Equal(2.45, result.CompareValue!.Value, 9);
        Assert.Equal("Pass", result.Evaluation.Status);
    }

    [Fact]
    public void Ctdi_weighted_is_a_third_centre_and_two_thirds_periphery()
    {
        var test = T("ctdiW", "frac(1, 3) {c} + frac(2, 3) mean({p1}, {p2}, {p3}, {p4})", "c,p1,p2,p3,p4", decimals: 2);
        var result = Run(test, "c=20", "p1=28", "p2=30", "p3=32", "p4=30");
        Assert.Equal(20 / 3.0 + 2 / 3.0 * 30, result.Evaluation.Value!.Value, 9);
        Assert.Equal(26.67, result.CompareValue);
        Assert.Equal(26.6667, result.StoredValue);
    }

    [Fact]
    public void Ctdi_volume_uses_the_stored_weighted_value_through_a_cross_test_result()
    {
        var tests = new[]
        {
            T("ctdiW", "frac(1, 3) {c} + frac(2, 3) mean({p1}, {p2}, {p3}, {p4})", "c,p1,p2,p3,p4", name: "CTDIw"),
            T("ctdiVol", "{test.ctdiW.result} / {pitch}", "pitch", decimals: 2, max: "60", name: "CTDIvol")
        };
        var results = RunSuite(tests, new Dictionary<string, string[]>
        {
            ["ctdiW"] = new[] { "c=20", "p1=28", "p2=30", "p3=32", "p4=30" },
            ["ctdiVol"] = new[] { "pitch=0.5" }
        });
        Assert.Equal(26.6667, results["ctdiW"].StoredValue);
        // 26.6667 / 0.5, not 26.666666… / 0.5 = 53.33333…: the dependant sees what was stored.
        Assert.Equal(53.3334, results["ctdiVol"].Evaluation.Value!.Value, 9);
        Assert.Equal(53.33, results["ctdiVol"].CompareValue);
        Assert.Equal("Pass", results["ctdiVol"].Evaluation.Status);
        Assert.Equal(60, results["ctdiVol"].LimitMax);
    }

    [Fact]
    public void Ct_noise_is_the_sample_standard_deviation_of_the_region_means()
    {
        var test = T("noise", "sd({r1}, {r2}, {r3}, {r4}, {r5})", "r1,r2,r3,r4,r5", decimals: 2, max: "5");
        var result = Run(test, "r1=10", "r2=12", "r3=11", "r4=13", "r5=9");
        Assert.Equal(Math.Sqrt(2.5), result.Evaluation.Value!.Value, 9);
        Assert.Equal(1.58, result.CompareValue);
        Assert.Equal("Pass", result.Evaluation.Status);
    }

    [Fact]
    public void Timer_accuracy_is_the_error_against_the_set_time()
    {
        var test = Mapped(TestMethods.PercentError, 1, "-10", "10", ("ms100", 100));
        var result = Run(test, "ms100=98");
        Assert.Equal(-2, result.Evaluation.Value!.Value, 9);
        Assert.Equal("Pass", result.Evaluation.Status);
        Assert.Equal("Fail", Run(test, "ms100=111").Evaluation.Status);
    }

    [Fact]
    public void Reproducibility_is_the_coefficient_of_variation()
    {
        var test = Mapped(TestMethods.Cov, 3, null, "0.05", ("r1", 10), ("r2", 10), ("r3", 10));
        var good = Run(test, "r1=10", "r2=10.2", "r3=9.8");
        Assert.Equal(0.02, good.Evaluation.Value!.Value, 9);
        Assert.Equal("Pass", good.Evaluation.Status);
        var bad = Run(test, "r1=10", "r2=11", "r3=9");
        Assert.Equal(0.1, bad.Evaluation.Value!.Value, 9);
        Assert.Equal("Fail", bad.Evaluation.Status);
    }

    [Fact]
    public void Linearity_compares_the_reading_per_unit_across_settings()
    {
        var test = Mapped(TestMethods.Linearity, 3, null, "0.1", ("ma10", 10), ("ma20", 20), ("ma40", 40));
        var result = Run(test, "ma10=1.0", "ma20=2.1", "ma40=3.9");
        var expected = (0.105 - 0.0975) / (0.105 + 0.0975);
        Assert.Equal(expected, result.Evaluation.Value!.Value, 9);
        Assert.Equal("Pass", result.Evaluation.Status);
    }

    [Fact]
    public void Deviation_is_the_worst_difference_with_its_sign()
    {
        var test = Mapped(TestMethods.Deviation, 2, "-2", "2", ("a", 5), ("b", 10));
        var result = Run(test, "a=5.5", "b=7.5");
        Assert.Equal(-2.5, result.Evaluation.Value!.Value, 9);
        Assert.Equal("Fail", result.Evaluation.Status);
        Assert.Equal("Worst: Reading b", result.Evaluation.Detail);
    }
}
