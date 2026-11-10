using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.Testing;

/// <summary>
/// The tests performed on one unit type (e.g. "X-Ray (Portable)"), read from a JSON file in the
/// TestProtocols folder. Each test defines its inputs, how the result is worked out, its limits and
/// a step-by-step walkthrough.
/// </summary>
public sealed class TestProtocol
{
    /// <summary>Bumped when the protocol changes; stored with each test session.</summary>
    public int Version { get; set; } = 1;

    /// <summary>The unit modality this protocol is for (one of <see cref="Data.Modalities.All"/>).</summary>
    public string UnitType { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<string> Equipment { get; set; } = new();
    public List<string> GeneralNotes { get; set; } = new();
    public List<TestDefinition> Tests { get; set; } = new();

    /// <summary>The file it was read from (not part of the JSON).</summary>
    [JsonIgnore] public string? SourceFile { get; set; }

    public TestDefinition? Find(string? id) =>
        Tests.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Problems that would stop the protocol being used, or an empty list.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(UnitType)) problems.Add("The protocol has no unitType.");
        if (Tests.Count == 0) problems.Add("The protocol has no tests.");
        foreach (var dup in Tests.GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            problems.Add($"Test id \"{dup.Key}\" is used more than once.");
        foreach (var t in Tests)
        {
            if (string.IsNullOrWhiteSpace(t.Id)) problems.Add($"Test \"{t.Name}\" has no id.");
            if (!TestMethods.All.Contains(t.Method, StringComparer.OrdinalIgnoreCase))
                problems.Add($"Test \"{t.Id}\" has an unknown method \"{t.Method}\".");
            if (t.Inputs.Count == 0) problems.Add($"Test \"{t.Id}\" has no inputs.");
            if (TestMethods.NeedsTarget(t.Method) && t.Inputs.Any(i => i.Nominal is null))
                problems.Add($"Test \"{t.Id}\" ({t.Method}) needs a nominal value on every input.");
        }

        return problems;
    }
}

/// <summary>How a test's inputs become its result.</summary>
public static class TestMethods
{
    /// <summary>The average of the entered values.</summary>
    public const string Value = "value";

    /// <summary>Each input has a target; the result is the worst percentage error (keeping its sign).</summary>
    public const string PercentError = "percentError";

    /// <summary>Each input has a target; the result is the worst difference (measured − target).</summary>
    public const string Deviation = "deviation";

    /// <summary>Repeated readings; the result is the coefficient of variation (SD ÷ mean).</summary>
    public const string Cov = "cov";

    /// <summary>Readings at several mAs (targets); result is (max − min) ÷ (max + min) of reading per mAs.</summary>
    public const string Linearity = "linearity";

    /// <summary>Items marked Pass / Fail / N/A; passes when nothing fails.</summary>
    public const string Checklist = "checklist";

    public static readonly IReadOnlyList<string> All = new[] { Value, PercentError, Deviation, Cov, Linearity, Checklist };

    public static bool Is(string? method, string name) => string.Equals(method, name, StringComparison.OrdinalIgnoreCase);

    public static bool NeedsTarget(string? method) => Is(method, PercentError) || Is(method, Deviation) || Is(method, Linearity);

    public static bool IsNumeric(string? method) => !Is(method, Checklist);
}

public sealed class TestDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Section { get; set; } = "General";

    /// <summary>The standard or report the test comes from (e.g. "AAPM Report 74").</summary>
    public string? Reference { get; set; }

    public string Method { get; set; } = TestMethods.Value;
    public string? ResultUnit { get; set; }
    public int Decimals { get; set; } = 2;
    public List<TestInput> Inputs { get; set; } = new();
    public TestLimits? Limits { get; set; }

    /// <summary>The pass criteria in words.</summary>
    public string? Criteria { get; set; }

    /// <summary>How demonstration data is made up for this test (not used for real testing).</summary>
    public TestSample? Sample { get; set; }

    public TestWalkthrough Walkthrough { get; set; } = new();

    [JsonIgnore] public bool IsChecklist => TestMethods.Is(Method, TestMethods.Checklist);

    /// <summary>True on a report's definition of a suite test whose formula reads a target (its stored method is only "formula").</summary>
    [JsonIgnore] public bool FormulaUsesTargets { get; init; }

    [JsonIgnore] public bool HasTargets => TestMethods.NeedsTarget(Method) || FormulaUsesTargets;

    public string FormatResult(double? value) => TestFormat.Number(value, Decimals);

    /// <summary>The limits in words, e.g. "± 5 %", "≥ 2.9 mm Al", "≤ 0.05", "—".</summary>
    public string LimitText => TestFormat.Limits(Limits?.Min, Limits?.Max, Decimals, ResultUnit, IsChecklist);
}

public sealed class TestInput
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;

    /// <summary>The set / expected value (the target for percentError, deviation and linearity tests).</summary>
    public double? Nominal { get; set; }

    public string? Unit { get; set; }
}

/// <summary>Limits on the result; either may be open.</summary>
public sealed class TestLimits
{
    public double? Min { get; set; }
    public double? Max { get; set; }
}

/// <summary>Parameters for made-up demonstration readings.</summary>
public sealed class TestSample
{
    /// <summary>Random spread: a fraction of the nominal value, or an absolute amount when <see cref="Absolute"/>.</summary>
    public double Spread { get; set; } = 0.05;

    /// <summary>A systematic offset (same units as <see cref="Spread"/>).</summary>
    public double Bias { get; set; }

    public bool Absolute { get; set; }

    /// <summary>Linearity tests: reading per unit of the target (e.g. mGy per mAs).</summary>
    public double Scale { get; set; } = 1;
}

/// <summary>The Testing Walkthrough entry for one test.</summary>
public sealed class TestWalkthrough
{
    public string? Purpose { get; set; }
    public List<string> Equipment { get; set; } = new();
    public List<string> Steps { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public List<ManufacturerNote> ManufacturerNotes { get; set; } = new();
}

/// <summary>A note that only applies to one manufacturer (and optionally one model).</summary>
public sealed class ManufacturerNote
{
    public string Make { get; set; } = string.Empty;
    public string? Model { get; set; }
    public string Note { get; set; } = string.Empty;

    public bool AppliesTo(string? make, string? model) =>
        !string.IsNullOrWhiteSpace(make) &&
        string.Equals(Make.Trim(), make.Trim(), StringComparison.OrdinalIgnoreCase) &&
        (string.IsNullOrWhiteSpace(Model) ||
         string.Equals(Model.Trim(), model?.Trim(), StringComparison.OrdinalIgnoreCase));

    public string Heading => string.IsNullOrWhiteSpace(Model) ? $"{Make} (all models)" : $"{Make} {Model}";
}

/// <summary>Number and limit formatting shared by the editor, charts and reports.</summary>
public static class TestFormat
{
    private static CultureInfo C => CultureInfo.CurrentCulture;

    public static string Number(double? value, int decimals)
    {
        if (value is not { } v || double.IsNaN(v) || double.IsInfinity(v)) return "—";
        var rounded = Math.Round(v, Math.Clamp(decimals, 0, 6));
        return (rounded == 0 ? 0 : rounded).ToString("F" + Math.Clamp(decimals, 0, 6), C);   // no "-0.0"
    }

    public static string Limits(double? min, double? max, int decimals, string? unit, bool checklist = false)
    {
        if (checklist) return "All items pass";
        var u = string.IsNullOrWhiteSpace(unit) ? "" : " " + unit;
        return (min, max) switch
        {
            ({ } lo, { } hi) when Math.Abs(lo + hi) < 1e-9 => $"± {Number(hi, decimals)}{u}",
            ({ } lo, { } hi) => $"{Number(lo, decimals)} – {Number(hi, decimals)}{u}",
            ({ } lo, null) => $"≥ {Number(lo, decimals)}{u}",
            (null, { } hi) => $"≤ {Number(hi, decimals)}{u}",
            _ => "—"
        };
    }

    public static bool WithinLimits(double value, double? min, double? max) =>
        (min is not { } lo || value >= lo - 1e-9) && (max is not { } hi || value <= hi + 1e-9);

    /// <summary>Reads a number typed in the current culture or with a '.' decimal point.</summary>
    public static bool TryParse(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, C, out value) ||
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
