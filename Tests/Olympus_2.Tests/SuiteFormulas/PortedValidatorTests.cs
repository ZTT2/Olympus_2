// Ported from Tests/Olympus_2.Tests/Formulas/FormulaValidatorTests.cs (old engine) to the suite engine.
// Ported with a changed check (the engine's own rule differs; the case is kept):
//   Reports_problem "{const.pie}": asserts F201 only; the "did you mean {const.pi}" hint is not given, because the
//     built-in constants are not in the suite's constant list that the validator takes.
//   Reports_problem "sqr(4)": asserts F103 only; the unknown-function parse error has no "did you mean sqrt" hint.
//   Input_properties_are_in_guide_order: the editor's list (FormulaEditorModel.InputProperties) puts target third.
//   Greek_symbol_in_a_subscript_is_typesetting: a Greek subscript on a variable is F103 (subscripts are only
//     supported on linfit(…)_n), not typesetting-only; asserted as F103.
// Not ported:
//   Reports_problem "{test.hvx.result}": "must come earlier" is not a rule of the suite engine (tests may be in any order).
//   Reports_problem "{exposure.target}": the validation context has no per-input target flag; target is valid on every input.
//   Reports_problem "{kvp80.sd}": the validator has no single-reading check for input properties.
//   Reports_problem "{exposure.i}" etc. are ported; the old condition-number case "{kvp80.average}" is now F216 (a condition may
//     only read unit attributes and constants), so the number-in-condition case is ported on {unit.kvpMax} (F212).

using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.SuiteFormulas;

public class PortedValidatorTests
{
    private static readonly string[] InputIds =
    {
        "kvp80", "exposure", "thickness", "reading", "mas", "mean", "sd", "misalignment", "sid", "dose"
    };

    private static readonly Dictionary<string, string> Readings = new(StringComparer.Ordinal)
    {
        ["kvp80"] = "1", ["exposure"] = "n", ["thickness"] = "n", ["reading"] = "n", ["mas"] = "n",
        ["mean"] = "1", ["sd"] = "1", ["misalignment"] = "4", ["sid"] = "1", ["dose"] = "n"
    };

    private static readonly Dictionary<string, UnitAttributeInfo> UnitAttributes = new(StringComparer.Ordinal)
    {
        ["make"] = new UnitAttributeInfo("Make", UnitAttributeKind.Text),
        ["model"] = new UnitAttributeInfo("Model", UnitAttributeKind.Text),
        ["serial"] = new UnitAttributeInfo("Serial number", UnitAttributeKind.Text),
        ["kvpMax"] = new UnitAttributeInfo("kVp maximum", UnitAttributeKind.Number),
        ["hasTomo"] = new UnitAttributeInfo("Tomosynthesis", UnitAttributeKind.Boolean),
        ["expectedOutput"] = new UnitAttributeInfo("Expected output", UnitAttributeKind.Number)
    };

    /// <summary>The old GuideSchema as one validation context: the inputs, one suite constant, the tests and the unit attributes.</summary>
    private static ValidationContext Context(FormulaPart part = FormulaPart.Formula) =>
        new(part, "t", InputIds, new[] { "mmAlPerMmCu" }, new Dictionary<string, bool> { ["output"] = false, ["t"] = false })
        {
            InputReadings = Readings,
            UnitAttributes = UnitAttributes
        };

    private static IReadOnlyList<FormulaError> Check(string source, FormulaPart part = FormulaPart.Formula) =>
        FormulaValidator.Validate(source, Context(part)).Errors;

    // ---------------------------------------------------------------- one row per rule

    [Theory]
    [InlineData("{kvp8}", "F201", "kvp80")]
    [InlineData("{kvp80.avg}", "F202", "average")]
    [InlineData("{kvp80.Average}", "F202", "average")]
    [InlineData("{test.outpt.result}", "F206", "output")]
    [InlineData("{unit.make2}", "F215", "make")]
    [InlineData("{exposure.i}", "F214", null)]
    [InlineData("{misalignment.5}", "F213", null)]
    [InlineData("{misalignment.0}", "F213", null)]
    [InlineData("sd({kvp80})", "F204", null)]
    [InlineData("{kvp80} < 5", "F205", null)]
    [InlineData("{exposure}", "F212", null)]
    [InlineData("sqrt({kvp80}, 2)", "F204", null)]
    [InlineData("pi times 2", "F103", "{const.pi}")]
    public void Reports_problem(string source, string code, string? suggestion)
    {
        var error = Assert.Single(Check(source));

        Assert.Equal(code, error.Code);
        Assert.Equal(suggestion, error.Suggestion);
    }

    [Fact]
    public void Number_in_a_condition_is_F212_and_an_input_in_a_condition_is_F216()
    {
        Assert.Equal("F212", Assert.Single(Check("{unit.kvpMax}", FormulaPart.When)).Code);
        Assert.Equal("F216", Assert.Single(Check("{kvp80.average}", FormulaPart.When)).Code);
    }

    [Theory]
    [InlineData("foo + 1")]
    [InlineData("n + 1")]
    public void Names_outside_braces_are_parse_errors(string source)
    {
        Assert.Equal("F101", Assert.Single(Check(source)).Code);
    }

    [Fact]
    public void Unknown_const_is_F201()
    {
        Assert.Equal("F201", Assert.Single(Check("{const.pie}")).Code);
    }

    [Fact]
    public void Unknown_function_is_F103_at_the_name()
    {
        var error = Assert.Single(Check("1 + sqr(4)"));

        Assert.Equal("F103", error.Code);
        Assert.Equal((4, 3), (error.Start, error.Length));
    }

    [Fact]
    public void Replacement_spans_the_whole_reference()
    {
        const string source = "1 + {kvp80.avg}";

        var error = Assert.Single(Check(source));

        Assert.Equal((4, 11), (error.Start, error.Length));
        Assert.Equal("average", error.Suggestion);
        Assert.Equal("1 + {kvp80.average}", FormulaEditorModel.ApplyFix(source, error));
    }

    [Fact]
    public void Bound_index_variable_and_n_are_valid_inside_a_big_operator()
    {
        Assert.Empty(Check("sum_(i=1)^(n) {exposure.i}"));
        Assert.Empty(Check("sum_(k=1)^({exposure.count}) {exposure.k} times k"));
        Assert.Contains(Check("sum_(i=1)^(3) {exposure.i} + {exposure.i}"), e => e.Code == "F214");
    }

    [Fact]
    public void Greek_symbol_in_a_subscript_is_F103()
    {
        Assert.Equal("F103", Assert.Single(Check("{kvp80.average}_mu")).Code);
    }

    [Fact]
    public void Collects_all_errors_in_source_order()
    {
        var errors = Check("{kvp8} + {foo.x} + {const.zz}");

        Assert.Equal(3, errors.Count);
        Assert.Equal(new[] { 0, 9, 19 }, errors.Select(e => e.Start).ToArray());
    }

    [Fact]
    public void Parse_errors_pass_through_unchanged()
    {
        var parsed = FormulaParser.Parse("1 +");

        var errors = Check("1 +");

        Assert.NotEmpty(parsed.Errors);
        Assert.Equal(parsed.Errors, errors);
    }

    [Fact]
    public void Unknown_types_never_give_type_errors()
    {
        Assert.Empty(Check("{unit.hasTomo}", FormulaPart.When));
        Assert.Empty(Check("{unit.kvpMax}", FormulaPart.Formula));
        Assert.Empty(Check("{test.output.result}", FormulaPart.Formula));
    }

    [Fact]
    public void Long_flat_chain_validates()
    {
        // 999 terms is the longest chain the parser's 2000-character limit allows.
        var source = string.Join("+", Enumerable.Repeat("1", 999));

        Assert.Empty(Check(source));
        Assert.Equal("F212", Assert.Single(Check(source, FormulaPart.When)).Code);
    }

    [Fact]
    public void Input_properties_are_in_editor_order()
    {
        Assert.Equal(
            new[] { "average", "mean", "target", "sd", "cov", "min", "max", "range", "sum", "count", "median", "first", "last", "worst" },
            FormulaEditorModel.InputProperties);
    }

    // ---------------------------------------------------------------- guide examples

    [Fact]
    public void Valid_guide_examples_have_no_errors()
    {
        var numbers = new[]
        {
            "({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100",
            "percenterror({kvp80}, {kvp80.target})",
            "{exposure.cov} times 100",
            "sqrt(sum_(i=1)^({exposure.count}) ({exposure.i} - {exposure.average})^2 / ({exposure.count} - 1)) / {exposure.average} times 100",
            "halfvalue({thickness}, {reading})",
            "linearity({mas}, {mas.target})",
            "{sd.average} / ({mean.average} + 1000) times 100",
            "{misalignment.worst}",
            "0.02 times {sid.average}",
            "-0.1 times {kvp80.target}",
            "0.1 times {kvp80.target}",
            "-5",
            "5",
            "cases(3 \"if\" {unit.kvpMax} > 125, 2.5 \"otherwise\")",
            "({test.output.result} - {unit.expectedOutput}) / {unit.expectedOutput} times 100",
            "cases({dose.max} \"if\" {unit.make} = \"GE\", {dose.average} \"otherwise\")",
            "{const.mmAlPerMmCu} times {const.pi}",
        };
        var conditions = new[]
        {
            "{unit.hasTomo}",
            "{unit.kvpMax} >= 125 and {unit.make} != \"Siemens\"",
        };

        foreach (var source in numbers)
            Assert.True(Check(source).Count == 0, $"{source} → {string.Join("; ", Check(source).Select(e => e.Message))}");
        foreach (var source in conditions)
        {
            var errors = Check(source, FormulaPart.When);
            Assert.True(errors.Count == 0, $"{source} → {string.Join("; ", errors.Select(e => e.Message))}");
        }
    }

    [Fact]
    public void References_list_every_input_and_test_once()
    {
        var parsed = FormulaParser.Parse("{a.average} + {a.average} times {a.sd} + {test.output.result} - {unit.make} + sum_(i=1)^(n) {a.i}");
        Assert.True(parsed.Ok);

        Assert.Equal(new[] { "a" }, FormulaWalker.InputIds(parsed.Root!));
        Assert.Equal(new[] { "output" }, FormulaWalker.TestIds(parsed.Root!));
    }
}
