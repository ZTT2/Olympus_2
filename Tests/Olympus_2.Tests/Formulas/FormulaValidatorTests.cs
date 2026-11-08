using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

public class FormulaValidatorTests
{
    private static FormulaSchema GuideSchema() => new(
        new[]
        {
            new InputSchema("kvp80", "1", true),
            new InputSchema("exposure", "n", false),
            new InputSchema("thickness", "n", false),
            new InputSchema("reading", "n", false),
            new InputSchema("mas", "n", true),
            new InputSchema("mean", "1", false),
            new InputSchema("sd", "1", false),
            new InputSchema("misalignment", "4", false),
            new InputSchema("sid", "1", false),
            new InputSchema("dose", "n", false),
        },
        new[] { "output" },
        new[] { "kvpMax", "hasTomo", "make", "model", "serial", "expectedOutput" },
        new[] { "pi", "e", "mmAlPerMmCu" });

    private static IReadOnlyList<FormulaError> Check(string source, FormulaKind kind = FormulaKind.Number) =>
        FormulaValidator.Validate(source, GuideSchema(), kind);

    // ---------------------------------------------------------------- one row per rule

    [Theory]
    [InlineData("{kvp8}", FormulaKind.Number, "Unknown input \"kvp8\" — did you mean \"kvp80\"?", "{kvp80}")]
    [InlineData("{kvp80.avg}", FormulaKind.Number, "Unknown property \".avg\" — did you mean \".average\"?", "{kvp80.average}")]
    [InlineData("{kvp80.Average}", FormulaKind.Number, "did you mean \".average\"?", "{kvp80.average}")]
    [InlineData("{test.hvx.result}", FormulaKind.Number, "\"hvx\" must come earlier in the suite", null)]
    [InlineData("{test.outpt.result}", FormulaKind.Number, "Unknown test \"outpt\" — did you mean \"output\"?", "{test.output.result}")]
    [InlineData("{unit.make2}", FormulaKind.Number, "Unknown unit attribute \"make2\" — did you mean \"make\"?", "{unit.make}")]
    [InlineData("{const.pie}", FormulaKind.Number, "Unknown constant \"pie\" — did you mean \"pi\"?", "{const.pi}")]
    [InlineData("{exposure.target}", FormulaKind.Number, "\"exposure\" has no target", null)]
    [InlineData("{exposure.i}", FormulaKind.Number, "only works inside sum or product", null)]
    [InlineData("{misalignment.5}", FormulaKind.Number, "\"misalignment\" has 4 readings, so \".5\" does not exist", null)]
    [InlineData("{misalignment.0}", FormulaKind.Number, "counted from 1", null)]
    [InlineData("{kvp80.sd}", FormulaKind.Number, "\"kvp80\" has one reading, so sd is always undefined", null)]
    [InlineData("sd({kvp80})", FormulaKind.Number, "\"kvp80\" has one reading, so sd is always undefined", null)]
    [InlineData("{kvp80} < 5", FormulaKind.Number, "This formula gives true/false, not a number", null)]
    [InlineData("{kvp80.average}", FormulaKind.Condition, "This formula gives a number, not true/false", null)]
    [InlineData("{exposure}", FormulaKind.Number, "gives a list of readings, not a number", null)]
    [InlineData("sqrt({kvp80}, 2)", FormulaKind.Number, "\"sqrt\" takes 1 argument, not 2", null)]
    [InlineData("sqr(4)", FormulaKind.Number, "Unknown function \"sqr\" — did you mean \"sqrt\"?", "sqrt")]
    [InlineData("pi times 2", FormulaKind.Number, "\"pi\" has no value; use {const.pi}", "{const.pi}")]
    [InlineData("foo + 1", FormulaKind.Number, "\"foo\" is not a function or symbol; variables need braces: {foo}", null)]
    [InlineData("n + 1", FormulaKind.Number, "\"n\" is only valid inside sum or product", null)]
    public void Reports_problem(string source, FormulaKind kind, string messageFragment, string? replacement)
    {
        var errors = Check(source, kind);

        var error = Assert.Single(errors, e => e.Message.Contains(messageFragment));
        Assert.Equal(replacement, error.Replacement);
    }

    [Fact]
    public void Replacement_spans_the_whole_reference()
    {
        const string source = "1 + {kvp80.avg}";

        var error = Assert.Single(Check(source));

        Assert.Equal((4, 11), (error.Start, error.Length));
        Assert.Equal("average", error.Suggestion);
        Assert.Equal("1 + {kvp80.average}", source.Remove(error.Start, error.Length).Insert(error.Start, error.Replacement!));
    }

    [Fact]
    public void Unknown_function_replaces_the_name_only()
    {
        var error = Assert.Single(Check("1 + sqr(4)"));

        Assert.Equal((4, 3), (error.Start, error.Length));
        Assert.Equal("sqrt", error.Replacement);
    }

    [Fact]
    public void Bound_index_variable_and_n_are_valid_inside_a_big_operator()
    {
        Assert.Empty(Check("sum_(i=1)^(n) {exposure.i}"));
        Assert.Empty(Check("sum_(k=1)^({exposure.count}) {exposure.k} times k"));
        Assert.Contains(Check("sum_(i=1)^(3) {exposure.i} + {exposure.i}"), e => e.Message.Contains("only works inside"));
    }

    [Fact]
    public void Greek_symbol_in_a_subscript_is_typesetting()
    {
        Assert.Empty(Check("{kvp80.average}_mu"));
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
        Assert.Empty(Check("{unit.hasTomo}", FormulaKind.Condition));
        Assert.Empty(Check("{unit.kvpMax}", FormulaKind.Number));
        Assert.Empty(Check("{test.output.result}", FormulaKind.Number));
    }

    [Fact]
    public void Long_flat_chain_validates()
    {
        var source = string.Join("+", Enumerable.Repeat("1", 5000));

        Assert.Empty(Check(source));
        Assert.Equal("This formula gives a number, not true/false", Assert.Single(Check(source, FormulaKind.Condition)).Message);
    }

    [Fact]
    public void Input_properties_are_in_guide_order()
    {
        Assert.Equal(
            new[] { "average", "mean", "sd", "cov", "min", "max", "range", "sum", "count", "median", "first", "last", "worst", "target" },
            FormulaValidator.InputProperties);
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
            var errors = Check(source, FormulaKind.Condition);
            Assert.True(errors.Count == 0, $"{source} → {string.Join("; ", errors.Select(e => e.Message))}");
        }
    }

    [Fact]
    public void ReferencesOf_lists_every_path_once()
    {
        var parsed = FormulaParser.Parse("{a.average} + {a.average} times {a.sd} + {test.output.result} - {unit.make} + sum_(i=1)^(n) {a.i}");
        Assert.True(parsed.Ok);

        var paths = FormulaValidator.ReferencesOf(parsed.Node!);

        Assert.Equal(
            new[] { "a.average", "a.sd", "output.result", "make", "a.i" },
            paths.Select(p => p.Property is null ? p.Id : $"{p.Id}.{p.Property}").ToArray());
    }
}
