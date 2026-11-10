using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The ready-made shapes of a suite test that Suggest From Pattern offers in the test designer (spec §8.3).</summary>
public enum TestPattern
{
    /// <summary>The percent error of a reading against its target, limits -p and p.</summary>
    PercentErrorVsTarget,

    /// <summary>The coefficient of variation of several readings, times 100, with a maximum.</summary>
    CoefficientOfVariation,

    /// <summary>The difference of a reading from its target, limits as numbers in the result unit.</summary>
    DeviationVsTarget,

    /// <summary>The difference of a reading from its target, limits a percent of the target on each side.</summary>
    WithinPercentOfTarget,

    /// <summary>The linearity of an output against a setting.</summary>
    Linearity,

    /// <summary>The half-value layer interpolated from thickness and reading.</summary>
    InterpolatedHalfValue,

    /// <summary>A checklist test with three placeholder items.</summary>
    Checklist,

    /// <summary>An informational test: its result is Recorded, never Pass or Fail.</summary>
    Informational
}

/// <summary>The on-screen name and a one-line description of each <see cref="TestPattern"/>.</summary>
public static class TestPatternInfo
{
    private static readonly TestPattern[] AllPatterns =
    {
        TestPattern.PercentErrorVsTarget, TestPattern.CoefficientOfVariation, TestPattern.DeviationVsTarget,
        TestPattern.WithinPercentOfTarget, TestPattern.Linearity, TestPattern.InterpolatedHalfValue,
        TestPattern.Checklist, TestPattern.Informational
    };

    /// <summary>The eight patterns in the order the Suggest From Pattern list shows them.</summary>
    public static IReadOnlyList<TestPattern> All => AllPatterns;

    /// <summary>The on-screen name of a pattern, in Title Case.</summary>
    public static string DisplayName(TestPattern pattern) => pattern switch
    {
        TestPattern.PercentErrorVsTarget => "Percent Error Vs Target",
        TestPattern.CoefficientOfVariation => "Coefficient Of Variation",
        TestPattern.DeviationVsTarget => "Deviation Vs Target",
        TestPattern.WithinPercentOfTarget => "Within ± % Of Target",
        TestPattern.Linearity => "Linearity",
        TestPattern.InterpolatedHalfValue => "Interpolated Half-Value",
        TestPattern.Checklist => "Checklist",
        TestPattern.Informational => "Informational",
        _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null)
    };

    /// <summary>A one-line description of what a pattern writes: the formula and the limits.</summary>
    public static string Description(TestPattern pattern) => pattern switch
    {
        TestPattern.PercentErrorVsTarget => "The percent error of the reading against its target, limited to minus and plus a percent.",
        TestPattern.CoefficientOfVariation => "The coefficient of variation of several readings as a percent, with a maximum.",
        TestPattern.DeviationVsTarget => "The deviation of the reading from its target, limited to numbers in the result unit.",
        TestPattern.WithinPercentOfTarget => "The deviation of the reading from its target, limited to a percent of the target on each side.",
        TestPattern.Linearity => "The linearity of an output against a setting, from several readings.",
        TestPattern.InterpolatedHalfValue => "The half-value layer interpolated from the thickness and the reading.",
        TestPattern.Checklist => "A checklist test with three placeholder items to rename.",
        TestPattern.Informational => "A test whose average is recorded, with no limits: its result is Recorded.",
        _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null)
    };
}

/// <summary>What <see cref="TestPatterns.Create"/> needs to fill a pattern's suite test in.</summary>
public sealed record PatternOptions
{
    /// <summary>The name of the new test (required text).</summary>
    public string Name { get; init; } = "New test";

    /// <summary>The id of the new test; null means derived from <see cref="Name"/> as a lower_snake_case id.</summary>
    public string? Id { get; init; }

    /// <summary>The section the test belongs to.</summary>
    public string Section { get; init; } = "General";

    /// <summary>The formula variable name of the main input.</summary>
    public string InputId { get; init; } = "x";

    /// <summary>The label of the main input; null means the <see cref="Name"/>.</summary>
    public string? InputLabel { get; init; }

    /// <summary>The unit of the main input.</summary>
    public string? Unit { get; init; }

    /// <summary>The target of the main input.</summary>
    public double? Nominal { get; init; }

    /// <summary>The p of the percent patterns (the limits are minus p and plus p percent).</summary>
    public double Percent { get; init; } = 5;

    /// <summary>The numeric limit for Deviation Vs Target and Coefficient Of Variation, in the result unit.</summary>
    public double? Limit { get; init; }

    /// <summary>The unit of the result.</summary>
    public string? ResultUnit { get; init; }

    /// <summary>The decimals the result is shown with.</summary>
    public int Decimals { get; init; } = 2;

    /// <summary>
    /// The formula variable name of the second input: Linearity's setting, Half-value's reading.
    /// Null means the pattern's default names, <c>setting</c> and <c>reading</c>.
    /// </summary>
    public string? SecondInputId { get; init; }
}

/// <summary>Writes a ready suite test from a <see cref="TestPattern"/> (spec §8.3).</summary>
public static class TestPatterns
{
    /// <summary>
    /// Creates the suite test of a pattern: inputs, formula, limits and symbols, filled from the options.
    /// The test is not added to any suite; the test designer opens it in the editor.
    /// </summary>
    /// <param name="pattern">The pattern to write.</param>
    /// <param name="options">The name, input names, target and limits to fill in.</param>
    public static SuiteTest Create(TestPattern pattern, PatternOptions options)
    {
        var name = string.IsNullOrWhiteSpace(options.Name) ? "New test" : options.Name.Trim();
        var id = string.IsNullOrWhiteSpace(options.Id) ? DeriveId(name) : options.Id.Trim();
        var x = options.InputId;
        var test = new SuiteTest
        {
            Id = id,
            Name = name,
            Section = string.IsNullOrWhiteSpace(options.Section) ? "General" : options.Section.Trim(),
            ResultUnit = options.ResultUnit,
            Decimals = options.Decimals
        };
        var main = new SuiteInput
        {
            Id = x,
            Label = string.IsNullOrWhiteSpace(options.InputLabel) ? name : options.InputLabel.Trim(),
            Unit = options.Unit,
            Nominal = options.Nominal
        };

        switch (pattern)
        {
            case TestPattern.PercentErrorVsTarget:
                test.Inputs.Add(main);
                test.Formula = $"percenterror({Var(x)}, {Var(x + ".target")})";
                test.Limits = new SuiteLimits { Min = Num(-options.Percent), Max = Num(options.Percent) };
                break;

            case TestPattern.CoefficientOfVariation:
                main.Readings = "n";
                test.Inputs.Add(main);
                test.Formula = $"{Var(x + ".cov")} times 100";
                test.Limits = new SuiteLimits { Max = Num(options.Limit ?? 2) };
                break;

            case TestPattern.DeviationVsTarget:
                test.Inputs.Add(main);
                test.Formula = $"deviation({Var(x)}, {Var(x + ".target")})";
                var limit = options.Limit ?? 1;
                test.Limits = new SuiteLimits { Min = Num(-limit), Max = Num(limit) };
                break;

            case TestPattern.WithinPercentOfTarget:
                test.Inputs.Add(main);
                test.Formula = $"deviation({Var(x)}, {Var(x + ".target")})";
                var fraction = Num(options.Percent / 100);
                test.Limits = new SuiteLimits
                {
                    Min = "-" + fraction + " times " + Var(x + ".target"),
                    Max = fraction + " times " + Var(x + ".target")
                };
                break;

            case TestPattern.Linearity:
                var setting = string.IsNullOrWhiteSpace(options.SecondInputId) ? "setting" : options.SecondInputId.Trim();
                main.Label = string.IsNullOrWhiteSpace(options.InputLabel) ? "Output" : options.InputLabel.Trim();
                main.Readings = "n";
                test.Inputs.Add(main);
                test.Inputs.Add(new SuiteInput { Id = setting, Label = "Setting", Readings = "n" });
                test.Formula = $"linearity({Var(x)}, {Var(setting)})";
                test.Limits = new SuiteLimits { Max = "0.05" };
                break;

            case TestPattern.InterpolatedHalfValue:
                var reading = string.IsNullOrWhiteSpace(options.SecondInputId) ? "reading" : options.SecondInputId.Trim();
                test.Inputs.Add(new SuiteInput { Id = "thickness", Label = "Thickness", Readings = "n" });
                test.Inputs.Add(new SuiteInput { Id = reading, Label = "Reading", Readings = "n" });
                test.Formula = $"halfvalue({Var("thickness")}, {Var(reading)})";
                test.Limits = new SuiteLimits { Min = "0" };   // a placeholder minimum to edit: no limits would warn W508
                break;

            case TestPattern.Checklist:
                test.Kind = SuiteTest.Checklist;
                for (var item = 1; item <= 3; item++)
                    test.Inputs.Add(new SuiteInput { Id = "item" + item.ToString(System.Globalization.CultureInfo.InvariantCulture), Label = "Placeholder item " + item.ToString(System.Globalization.CultureInfo.InvariantCulture) });
                break;

            case TestPattern.Informational:
                test.Kind = SuiteTest.Informational;
                main.Readings = "n";
                test.Inputs.Add(main);
                test.Formula = Var(x + ".average");
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null);
        }

        return test;
    }

    /// <summary>Wraps a formula variable name in braces, as the formula language writes it.</summary>
    private static string Var(string path) => "{" + path + "}";

    /// <summary>A number as the limit text is written: invariant culture, no trailing zeros.</summary>
    private static string Num(double value) => value.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The id a new test gets from its name: lower case, letters, digits and underscores, never empty, at most 40 characters.</summary>
    private static string DeriveId(string name)
    {
        // The validator wants lowerCamelCase ids (S408: a letter, then letters and digits).
        var words = System.Text.RegularExpressions.Regex.Matches(name, "[A-Za-z0-9]+").Select(m => m.Value).ToList();
        if (words.Count == 0) return "test";
        var id = words[0].ToLowerInvariant() + string.Concat(words.Skip(1).Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
        if (char.IsDigit(id[0])) id = "t" + id;
        return id.Length > 40 ? id[..40] : id;
    }
}
