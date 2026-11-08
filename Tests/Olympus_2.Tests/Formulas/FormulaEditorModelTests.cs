using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

/// <summary>The UI-free logic of the formula editor: colour classes, completions, brackets and fixes.</summary>
public class FormulaEditorModelTests
{
    internal static FormulaSchema Schema() => new(
        new[]
        {
            new InputSchema("kvp80", "1", true, "kVp"),
            new InputSchema("exposure", "n", false),
        },
        new[] { "output" },
        new[] { "make", "kvpMax" },
        new[] { "mmAlPerMmCu" });

    private static HighlightRun RunAt(IReadOnlyList<HighlightRun> runs, int index) =>
        runs.Single(r => index >= r.Start && index < r.Start + r.Length);

    private static IReadOnlyList<string> Labels(string source, int? caret = null) =>
        FormulaEditorModel.Completions(source, caret ?? source.Length, Schema()).Select(c => c.Label).ToList();

    [Fact]
    public void Highlight_classes_for_reference_kinds_functions_numbers()
    {
        const string source = "sqrt({kvp80}) + {test.output.result} * {unit.kvpMax} - {const.pi} times 2.5 // note";

        var runs = FormulaEditorModel.Highlight(source, Schema(), FormulaKind.Number);

        Assert.DoesNotContain(runs, r => r.Class == HighlightClass.Error);
        Assert.Equal(source.Length, runs.Sum(r => r.Length));
        Assert.Equal(HighlightClass.Function, RunAt(runs, 0).Class);
        Assert.Equal(HighlightClass.Input, RunAt(runs, source.IndexOf("{kvp80}", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Input, RunAt(runs, source.IndexOf("kvp80", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Test, RunAt(runs, source.IndexOf("output", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Unit, RunAt(runs, source.IndexOf("kvpMax", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Const, RunAt(runs, source.IndexOf("const.pi", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Symbol, RunAt(runs, source.IndexOf("times", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Number, RunAt(runs, source.IndexOf("2.5", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Comment, RunAt(runs, source.IndexOf("// note", StringComparison.Ordinal)).Class);
        Assert.Equal(HighlightClass.Plain, RunAt(runs, source.IndexOf('+')).Class);

        var text = FormulaEditorModel.Highlight("\"mA\"", Array.Empty<FormulaError>());
        Assert.Equal(HighlightClass.String, RunAt(text, 1).Class);
        Assert.Empty(FormulaEditorModel.Highlight("", null, FormulaKind.Number));
    }

    [Fact]
    public void Validator_errors_become_error_runs_with_message()
    {
        var runs = FormulaEditorModel.Highlight("{kvp8} + 1", Schema(), FormulaKind.Number);

        var error = RunAt(runs, 0);
        Assert.Equal(HighlightClass.Error, error.Class);
        Assert.Equal(0, error.Start);
        Assert.Equal(6, error.Length);
        Assert.Equal("Unknown input \"kvp8\" — did you mean \"kvp80\"?", error.Message);
        Assert.Equal(HighlightClass.Number, RunAt(runs, 9).Class);
        Assert.Null(RunAt(runs, 9).Message);

        // A problem at the end of the text (no length) still marks a character.
        var open = FormulaEditorModel.Highlight("(1 +", Schema(), FormulaKind.Number);
        Assert.Contains(open, r => r.Class == HighlightClass.Error && !string.IsNullOrEmpty(r.Message));
        // Lexer errors carry their message too.
        var unclosed = FormulaEditorModel.Highlight("{kvp80", Schema(), FormulaKind.Number);
        Assert.Equal(HighlightClass.Error, RunAt(unclosed, 0).Class);
        Assert.NotNull(RunAt(unclosed, 0).Message);
    }

    [Fact]
    public void Completions_after_open_brace_list_inputs_then_namespaces()
    {
        var completions = FormulaEditorModel.Completions("2 * {", 5, Schema());

        Assert.Equal(new[] { "kvp80", "exposure", "test.", "unit.", "const." }, completions.Select(c => c.Label));
        Assert.Equal("kvp80}", completions[0].Insert);
        Assert.Equal("kVp", completions[0].Detail);
        Assert.Equal("test.", completions[2].Insert);
        Assert.Equal(new[] { "test." }, Labels("{te"));
        Assert.Equal(new[] { "exposure" }, Labels("{EX"));
        Assert.Equal(new[] { "kvp80" }, Labels("{kvp80"));
    }

    [Fact]
    public void Completions_after_dot_list_properties()
    {
        var properties = FormulaEditorModel.Completions("{kvp80.", 7, Schema());
        Assert.Equal(FormulaValidator.InputProperties, properties.Select(c => c.Label));
        Assert.Equal("average}", properties[0].Insert);

        Assert.Equal(new[] { "average" }, Labels("{kvp80.av"));
        Assert.Empty(Labels("{exposure.ta")); // exposure has no target
        Assert.Equal(new[] { "output" }, Labels("{test."));
        Assert.Equal("output.result}", FormulaEditorModel.Completions("{test.", 6, Schema())[0].Insert);
        Assert.Equal(new[] { "result" }, Labels("{test.output."));
        Assert.Equal(new[] { "kvpMax" }, Labels("{unit.k"));
        Assert.Equal(new[] { "mmAlPerMmCu", "pi", "e" }, Labels("{const."));
        Assert.Empty(Labels("2.")); // a dot outside a reference
        Assert.Empty(Labels("max(1, 2) // {kvp80.")); // inside a comment
    }

    [Fact]
    public void Completions_for_word_prefix_list_functions()
    {
        var completions = FormulaEditorModel.Completions("1 + sq", 6, Schema());

        var sqrt = Assert.Single(completions, c => c.Label == "sqrt");
        Assert.Equal("sqrt(", sqrt.Insert);
        Assert.False(string.IsNullOrEmpty(sqrt.Detail));
        Assert.All(completions, c => Assert.StartsWith("sq", c.Label, StringComparison.OrdinalIgnoreCase));

        var alpha = Assert.Single(FormulaEditorModel.Completions("al", 2, Schema()), c => c.Label == "alpha");
        Assert.Equal("α", alpha.Detail);
        Assert.Equal("ω", FormulaEditorModel.Completions("omeg", 4, Schema()).Single().Detail);

        // Ctrl+Space with nothing typed: every function.
        Assert.Equal(FormulaFunctions.All.Count, FormulaEditorModel.Completions("1 + ", 4, Schema()).Count);
        Assert.Empty(Labels("\"sq")); // inside a string
        Assert.Empty(Labels("sq", 7)); // caret out of range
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
        Assert.Null(FormulaEditorModel.MatchingBracket("(1 + 2]", 7));  // mismatched pair
        Assert.Null(FormulaEditorModel.MatchingBracket("", 0));
    }

    [Fact]
    public void ApplyFix_replaces_text()
    {
        const string source = "{kvp8} + 1";
        var error = FormulaValidator.Validate(source, Schema(), FormulaKind.Number).First();

        Assert.Equal("{kvp80} + 1", FormulaEditorModel.ApplyFix(source, error));
        Assert.Equal("1 + {const.pi}", FormulaEditorModel.ApplyFix("1 + {const.pie}", new FormulaError(4, 11, "x", null, "{const.pi}")));
        Assert.Null(FormulaEditorModel.ApplyFix(source, new FormulaError(0, 6, "No replacement")));
        Assert.Null(FormulaEditorModel.ApplyFix(source, new FormulaError(8, 10, "Out of range", null, "x")));
    }
}
