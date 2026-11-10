using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>The UI-free logic of the formula editor on the suite engine: colour classes, completions, brackets and fixes.</summary>
public class FormulaEditorModelTests
{
    internal static ValidationContext Context(FormulaPart part = FormulaPart.Formula) =>
        new(part, "self", new[] { "kvp80", "exposure" }, new[] { "mmAlPerMmCu" },
            new Dictionary<string, bool> { ["output"] = false, ["self"] = false, ["check"] = true })
        {
            InputReadings = new Dictionary<string, string> { ["kvp80"] = "1", ["exposure"] = "n" },
            UnitAttributes = new Dictionary<string, UnitAttributeInfo>
            {
                ["maxKvp"] = new("Max tube potential", UnitAttributeKind.Number),
                ["hasTomo"] = new("Has tomosynthesis", UnitAttributeKind.Boolean),
                ["make"] = new("Make", UnitAttributeKind.Text)
            }
        };

    private static readonly IReadOnlyList<FormulaError> NoErrors = Array.Empty<FormulaError>();

    private static HighlightRun RunAt(IReadOnlyList<HighlightRun> runs, int index) =>
        runs.Single(r => index >= r.Start && index < r.Start + r.Length);

    private static IReadOnlyList<string> Labels(string source, int? caret = null, FormulaPart part = FormulaPart.Formula) =>
        FormulaEditorModel.Completions(source, caret ?? source.Length, Context(part)).Select(c => c.Label).ToList();

    [Fact]
    public void Highlight_classes_for_variable_kinds_functions_numbers()
    {
        const string source = "sqrt({kvp80}) + {test.output.result} * {unit.maxKvp} - {const.pi} times 2.5 // note";

        var runs = FormulaEditorModel.Highlight(source, Context());

        Assert.DoesNotContain(runs, r => r.Class == HighlightClass.Error);
        Assert.Equal(source.Length, runs.Sum(r => r.Length));
        Assert.Equal(HighlightClass.Function, RunAt(runs, 0).Class);
        Assert.Equal(HighlightClass.Input, RunAt(runs, source.IndexOf("{kvp80}", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Input, RunAt(runs, source.IndexOf("kvp80", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Test, RunAt(runs, source.IndexOf("output", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Unit, RunAt(runs, source.IndexOf("maxKvp", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Const, RunAt(runs, source.IndexOf("const.pi", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Symbol, RunAt(runs, source.IndexOf("times", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Number, RunAt(runs, source.IndexOf("2.5", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Comment, RunAt(runs, source.IndexOf("// note", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Plain, RunAt(runs, source.IndexOf('+')).Class);

        Assert.Empty(FormulaEditorModel.Highlight("", null));
        Assert.DoesNotContain(FormulaEditorModel.Highlight("   ", Context()), r => r.Class == HighlightClass.Error);
    }

    [Fact]
    public void Highlight_comments_run_to_the_end_of_the_line_and_hide_what_they_contain()
    {
        var runs = FormulaEditorModel.HighlightWithErrors("1 + 2 // note\n3", NoErrors);
        var comment = RunAt(runs, 8);
        Assert.Equal(HighlightClass.Comment, comment.Class);
        Assert.Equal(6, comment.Start);
        Assert.Equal(7, comment.Length);
        Assert.Equal(HighlightClass.Plain, RunAt(runs, 13).Class); // the line break
        Assert.Equal(HighlightClass.Number, RunAt(runs, 14).Class);

        // A comment may hold quotes and braces that would otherwise be errors.
        var quoted = FormulaEditorModel.Highlight("{kvp80} // {oops \"x", Context());
        Assert.DoesNotContain(quoted, r => r.Class == HighlightClass.Error);
        Assert.Equal(HighlightClass.Comment, RunAt(quoted, 10).Class);
        Assert.Equal(HighlightClass.Input, RunAt(quoted, 0).Class);
    }

    [Fact]
    public void Highlight_strings_unit_attributes_and_curly_quotes()
    {
        var runs = FormulaEditorModel.Highlight("{unit.make} = \"GE\"", Context(FormulaPart.When));
        Assert.DoesNotContain(runs, r => r.Class == HighlightClass.Error);
        Assert.Equal(HighlightClass.Unit, RunAt(runs, 3).Class);
        Assert.Equal(HighlightClass.String, RunAt(runs, 14).Class);
        Assert.Equal(HighlightClass.String, RunAt(runs, 15).Class);

        var curly = FormulaEditorModel.HighlightWithErrors("“GE”", NoErrors);
        Assert.Equal(HighlightClass.String, RunAt(curly, 1).Class);
        Assert.Equal(HighlightClass.String, RunAt(curly, 3).Class);
    }

    [Fact]
    public void Highlight_big_operators_cases_and_pasted_symbols()
    {
        var sum = FormulaEditorModel.HighlightWithErrors("sum_(i=1)^3 {i}", NoErrors);
        Assert.Equal(HighlightClass.Symbol, RunAt(sum, 0).Class);
        Assert.Equal(HighlightClass.Number, RunAt(sum, 7).Class);
        Assert.Equal(HighlightClass.Input, RunAt(sum, 12).Class);

        Assert.Equal(HighlightClass.Symbol, RunAt(FormulaEditorModel.HighlightWithErrors("product_(j=1)^2 2", NoErrors), 0).Class);
        Assert.Equal(HighlightClass.Symbol, RunAt(FormulaEditorModel.HighlightWithErrors("cases(1)", NoErrors), 0).Class);
        Assert.Equal(HighlightClass.Symbol, RunAt(FormulaEditorModel.HighlightWithErrors("pi", NoErrors), 0).Class);

        // "×" is read in place as "times": it keeps its position and is drawn as a symbol.
        var times = FormulaEditorModel.HighlightWithErrors("2×3", NoErrors);
        Assert.Equal(3, times.Sum(r => r.Length));
        Assert.Equal(HighlightClass.Symbol, RunAt(times, 1).Class);
    }

    [Fact]
    public void Validator_errors_become_error_runs_with_message()
    {
        var runs = FormulaEditorModel.Highlight("{kvp8} + 1", Context());

        var error = RunAt(runs, 0);
        Assert.Equal(HighlightClass.Error, error.Class);
        Assert.Equal(0, error.Start);
        Assert.Equal(6, error.Length);
        Assert.Equal("Unknown variable {kvp8} — did you mean {kvp80}?", error.Message);
        Assert.Equal(HighlightClass.Number, RunAt(runs, 9).Class);
        Assert.Null(RunAt(runs, 9).Message);

        // A problem at the end of the text (no length) still marks a character.
        var open = FormulaEditorModel.Highlight("(1 +", Context());
        Assert.Contains(open, r => r.Class == HighlightClass.Error && !string.IsNullOrEmpty(r.Message));
        // Lexer errors carry their message too.
        var unclosed = FormulaEditorModel.Highlight("{kvp80", Context());
        Assert.Equal(HighlightClass.Error, RunAt(unclosed, 0).Class);
        Assert.NotNull(RunAt(unclosed, 0).Message);
    }

    [Fact]
    public void Without_a_context_only_parse_errors_are_shown()
    {
        Assert.DoesNotContain(FormulaEditorModel.Highlight("{nothing} + 1", null), r => r.Class == HighlightClass.Error);
        Assert.Empty(FormulaEditorModel.ErrorsOf("{nothing} + 1", null));
        Assert.Single(FormulaEditorModel.ErrorsOf("(1 +", null));
        Assert.Contains(FormulaEditorModel.Highlight("(1 +", null), r => r.Class == HighlightClass.Error);
        Assert.Empty(FormulaEditorModel.ErrorsOf("", Context()));
        Assert.Equal("F201", Assert.Single(FormulaEditorModel.ErrorsOf("{nothing} + 1", Context())).Code);
    }

    [Fact]
    public void Completions_after_open_brace_list_inputs_then_namespaces()
    {
        var completions = FormulaEditorModel.Completions("2 * {", 5, Context());

        Assert.Equal(new[] { "kvp80", "exposure", "test.", "unit.", "const." }, completions.Select(c => c.Label));
        Assert.Equal("kvp80}", completions[0].Insert);
        Assert.Equal("input", completions[0].Detail);
        Assert.Equal("input, readings", completions[1].Detail);
        Assert.Equal("test.", completions[2].Insert);
        Assert.Equal(new[] { "test." }, Labels("{te"));
        Assert.Equal(new[] { "exposure" }, Labels("{EX"));
        Assert.Equal(new[] { "kvp80" }, Labels("{kvp80"));

        // {result} only in a limit; a condition has no inputs or tests.
        Assert.DoesNotContain("result", Labels("{"));
        Assert.Contains("result", Labels("{", part: FormulaPart.Max));
        Assert.Equal(new[] { "unit.", "const." }, Labels("{", part: FormulaPart.When));

        // With no context nothing but the namespaces is known.
        Assert.Equal(new[] { "test.", "unit.", "const." }, FormulaEditorModel.Completions("{", 1, null).Select(c => c.Label));
    }

    [Fact]
    public void Completions_after_dot_list_properties_tests_unit_attributes_and_constants()
    {
        var properties = FormulaEditorModel.Completions("{kvp80.", 7, Context());
        Assert.Equal(FormulaEditorModel.InputProperties, properties.Select(c => c.Label));
        Assert.Equal("average}", properties[0].Insert);

        Assert.Equal(new[] { "average" }, Labels("{kvp80.av"));
        Assert.Empty(Labels("{nothing."));
        Assert.Equal(new[] { "output" }, Labels("{test.")); // not the test itself, not a checklist
        Assert.Equal("output.result}", FormulaEditorModel.Completions("{test.", 6, Context())[0].Insert);
        Assert.Equal(new[] { "result" }, Labels("{test.output."));
        Assert.Equal(new[] { "maxKvp" }, Labels("{unit.max"));
        var units = FormulaEditorModel.Completions("{unit.", 6, Context());
        Assert.Equal(new[] { "maxKvp", "hasTomo", "make" }, units.Select(c => c.Label));
        Assert.Equal("Max tube potential", units[0].Detail);
        Assert.Equal("maxKvp}", units[0].Insert);
        Assert.Equal(new[] { "mmAlPerMmCu", "pi", "e" }, Labels("{const."));
        Assert.Empty(Labels("2.")); // a dot outside a variable
        Assert.Empty(Labels("max(1, 2) // {kvp80.")); // inside a comment
    }

    [Fact]
    public void Completions_for_word_prefix_list_functions_keywords_and_greek()
    {
        var completions = FormulaEditorModel.Completions("1 + sq", 6, Context());

        var sqrt = Assert.Single(completions, c => c.Label == "sqrt");
        Assert.Equal("sqrt(", sqrt.Insert);
        Assert.False(string.IsNullOrEmpty(sqrt.Detail));
        Assert.All(completions, c => Assert.StartsWith("sq", c.Label, StringComparison.OrdinalIgnoreCase));

        var alpha = Assert.Single(FormulaEditorModel.Completions("al", 2, Context()), c => c.Label == "alpha");
        Assert.Equal("α", alpha.Detail);
        Assert.Equal("ω", FormulaEditorModel.Completions("omeg", 4, Context()).Single().Detail);

        // Big operators and cases are offered by name.
        Assert.Equal("sum", Assert.Single(FormulaEditorModel.Completions("su", 2, Context())).Insert);
        Assert.Equal("product", Assert.Single(FormulaEditorModel.Completions("pro", 3, Context())).Insert);
        Assert.Equal("cases", Assert.Single(FormulaEditorModel.Completions("cas", 3, Context())).Insert);

        // Ctrl+Space with nothing typed: every function, plus sum, product and cases.
        Assert.Equal(FormulaFunctions.Names.Count() + 3, FormulaEditorModel.Completions("1 + ", 4, Context()).Count);
        Assert.Empty(Labels("\"sq")); // inside a string with no closing quote
        Assert.Empty(Labels("\"sq\" + 1", 2)); // inside a closed string
        Assert.Empty(Labels("1 // sq")); // inside a comment
        Assert.Empty(Labels("sq", 7)); // caret out of range
        Assert.Equal(new[] { "sqrt" }, Labels("1 // note\nsq"));
    }

    [Fact]
    public void MatchingBracket_finds_pair()
    {
        const string source = "sqrt((1 + 2) * {kvp80})";

        Assert.Equal((5, 7), FormulaEditorModel.MatchingBracket(source, 12));  // after "2)"
        Assert.Equal((5, 7), FormulaEditorModel.MatchingBracket(source, 6));   // after the inner "("
        Assert.Equal((4, 19), FormulaEditorModel.MatchingBracket(source, 23)); // after the last ")"
        Assert.Equal((15, 7), FormulaEditorModel.MatchingBracket(source, 15)); // before "{"
        Assert.Null(FormulaEditorModel.MatchingBracket(source, 0));
        Assert.Null(FormulaEditorModel.MatchingBracket(source, 99));

        Assert.Equal((0, 6), FormulaEditorModel.MatchingBracket("[1, 2]", 6));
        Assert.Null(FormulaEditorModel.MatchingBracket("\"(\" + 1", 2)); // bracket inside a string
        Assert.Null(FormulaEditorModel.MatchingBracket("1 // (x)", 6)); // bracket inside a comment
        Assert.Null(FormulaEditorModel.MatchingBracket("(1 + 2]", 7));  // mismatched pair
        Assert.Null(FormulaEditorModel.MatchingBracket("{kvp80", 1));  // an unclosed variable
        Assert.Null(FormulaEditorModel.MatchingBracket("", 0));
    }

    [Fact]
    public void ApplyFix_replaces_text()
    {
        const string source = "{kvp8} + 1";
        var error = FormulaValidator.Validate(source, Context()).Errors.First();

        Assert.Equal("{kvp80}", FormulaEditorModel.FixFor(source, error));
        Assert.Equal("{kvp80} + 1", FormulaEditorModel.ApplyFix(source, error));

        // A constant, a unit attribute, a test and a property each keep their own form.
        var constant = Assert.Single(FormulaValidator.Validate("1 + {const.mmAlPerMmC}", Context()).Errors);
        Assert.Equal("1 + {const.mmAlPerMmCu}", FormulaEditorModel.ApplyFix("1 + {const.mmAlPerMmC}", constant));
        var unit = Assert.Single(FormulaValidator.Validate("{unit.maxKv} > 1", Context(FormulaPart.Pass)).Errors);
        Assert.Equal("{unit.maxKvp} > 1", FormulaEditorModel.ApplyFix("{unit.maxKv} > 1", unit));
        var property = Assert.Single(FormulaValidator.Validate("{exposure.averge}", Context()).Errors);
        Assert.Equal("{exposure.average}", FormulaEditorModel.ApplyFix("{exposure.averge}", property));
        Assert.Equal("{test.output.result}",
            FormulaEditorModel.ApplyFix("{test.outpt.result}", new FormulaError("F206", "x", 0, 19, "output")));

        // An unknown input keeps its property: {kvp8.target} fixes to {kvp80.target}.
        const string withProperty = "0.1 times {kvp8.target}";
        var unknownInput = Assert.Single(FormulaValidator.Validate(withProperty, Context()).Errors);
        Assert.Equal("{kvp80.target}", FormulaEditorModel.FixFor(withProperty, unknownInput));
        Assert.Equal("0.1 times {kvp80.target}", FormulaEditorModel.ApplyFix(withProperty, unknownInput));

        // F103 on a bare constant name offers {const.x}; a symbol that is no constant offers nothing.
        var pi = Assert.Single(FormulaValidator.Validate("pi times 2", Context()).Errors);
        Assert.Equal("F103", pi.Code);
        Assert.Equal("{const.pi} times 2", FormulaEditorModel.ApplyFix("pi times 2", pi));
        var mu = Assert.Single(FormulaValidator.Validate("mu times 2", Context()).Errors);
        Assert.Equal("F103", mu.Code);
        Assert.Null(mu.Suggestion);
        Assert.Null(FormulaEditorModel.ApplyFix("mu times 2", mu));

        Assert.Null(FormulaEditorModel.ApplyFix(source, new FormulaError("F101", "No suggestion", 0, 6)));
        Assert.Null(FormulaEditorModel.ApplyFix(source, new FormulaError("F201", "Out of range", 8, 10, "x")));
    }
}
