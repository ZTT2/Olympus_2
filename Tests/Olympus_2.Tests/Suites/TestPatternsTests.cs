using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>The eight new-test patterns (spec §8.3): each writes a valid test with the spec's formula, limits and kind.</summary>
public class TestPatternsTests
{
    [Fact]
    public void Every_pattern_writes_a_test_with_an_id_and_a_name()
    {
        foreach (var pattern in TestPatternInfo.All)
        {
            var test = TestPatterns.Create(pattern, new PatternOptions { Name = TestPatternInfo.DisplayName(pattern) });
            Assert.False(string.IsNullOrWhiteSpace(test.Id), pattern.ToString());
            Assert.False(string.IsNullOrWhiteSpace(test.Name), pattern.ToString());
        }
    }

    [Fact]
    public void Every_pattern_passes_the_validator()
    {
        foreach (var pattern in TestPatternInfo.All)
        {
            var test = TestPatterns.Create(pattern, new PatternOptions
            {
                Id = "p" + pattern,
                Name = TestPatternInfo.DisplayName(pattern),
                Nominal = 100,
                Unit = "mm",
                ResultUnit = "mm"
            });
            // S411 (a test needs a walkthrough step) is expected: a new test has none until its author writes one.
            var problems = SuiteValidator.Validate(new SuiteDefinition { Tests = { test } }).Where(p => p.Code != "S411").ToList();

            Assert.Empty(problems);
        }
    }

    [Fact]
    public void Percent_error_writes_the_percent_error_formula_and_plus_and_minus_limits()
    {
        var test = TestPatterns.Create(TestPattern.PercentErrorVsTarget, new PatternOptions { Name = "Output", Percent = 5, Nominal = 100 });

        Assert.Equal("percenterror({x}, {x.target})", test.Formula);
        Assert.Equal("-5", test.Limits!.Min);
        Assert.Equal("5", test.Limits.Max);
        var input = Assert.Single(test.Inputs);
        Assert.Equal(100.0, input.Nominal);
        Assert.Null(input.Readings);
    }

    [Fact]
    public void Within_percent_writes_percent_of_target_limits()
    {
        var test = TestPatterns.Create(TestPattern.WithinPercentOfTarget, new PatternOptions { Name = "Output", Percent = 5, Nominal = 100 });

        Assert.Equal("deviation({x}, {x.target})", test.Formula);
        Assert.Equal("-0.05 times {x.target}", test.Limits!.Min);
        Assert.Equal("0.05 times {x.target}", test.Limits.Max);
    }

    [Fact]
    public void Coefficient_of_variation_has_the_cov_formula_and_a_maximum_only()
    {
        var test = TestPatterns.Create(TestPattern.CoefficientOfVariation, new PatternOptions { Name = "Uniformity" });

        Assert.Equal("{x.cov} times 100", test.Formula);
        Assert.Null(test.Limits!.Min);
        Assert.Equal("2", test.Limits.Max);
        Assert.Equal("n", Assert.Single(test.Inputs).Readings);
    }

    [Fact]
    public void Deviation_vs_target_uses_the_limit_on_each_side()
    {
        var test = TestPatterns.Create(TestPattern.DeviationVsTarget, new PatternOptions { Name = "Dev", Limit = 0.5 });

        Assert.Equal("deviation({x}, {x.target})", test.Formula);
        Assert.Equal("-0.5", test.Limits!.Min);
        Assert.Equal("0.5", test.Limits.Max);
    }

    [Fact]
    public void Linearity_and_half_value_name_their_inputs_and_formulas()
    {
        var linearity = TestPatterns.Create(TestPattern.Linearity, new PatternOptions { Name = "Lin" });
        Assert.Equal("linearity({x}, {setting})", linearity.Formula);
        Assert.Equal(new[] { "x", "setting" }, linearity.Inputs.Select(i => i.Id));

        var half = TestPatterns.Create(TestPattern.InterpolatedHalfValue, new PatternOptions { Name = "HVL" });
        Assert.Equal("halfvalue({thickness}, {reading})", half.Formula);
        Assert.Equal(new[] { "thickness", "reading" }, half.Inputs.Select(i => i.Id));
    }

    [Fact]
    public void Checklist_is_a_checklist_with_three_placeholder_items_and_no_formula()
    {
        var test = TestPatterns.Create(TestPattern.Checklist, new PatternOptions { Name = "Covers" });

        Assert.Equal(SuiteTest.Checklist, test.Kind);
        Assert.True(test.IsChecklist);
        Assert.Equal(3, test.Inputs.Count);
        Assert.All(test.Inputs, i => Assert.False(string.IsNullOrWhiteSpace(i.Label)));
        Assert.Null(test.Formula);
    }

    [Fact]
    public void Informational_is_informational_with_the_average_and_no_limits()
    {
        var test = TestPatterns.Create(TestPattern.Informational, new PatternOptions { Name = "Note" });

        Assert.Equal(SuiteTest.Informational, test.Kind);
        Assert.True(test.IsInformational);
        Assert.Equal("{x.average}", test.Formula);
        Assert.Null(test.Limits);
        Assert.Single(test.Inputs);
    }

    [Fact]
    public void The_id_is_derived_from_the_name_in_lower_camel_case()
    {
        var test = TestPatterns.Create(TestPattern.Checklist, new PatternOptions { Name = "My Test!" });

        Assert.Equal("myTest", test.Id);
        Assert.Equal("My Test!", test.Name);
    }

    [Fact]
    public void An_explicit_id_wins_over_the_name()
    {
        var test = TestPatterns.Create(TestPattern.Informational, new PatternOptions { Name = "My Test!", Id = "explicitId" });

        Assert.Equal("explicitId", test.Id);
    }
}
