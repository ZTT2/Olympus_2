using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.Designer;

/// <summary>The formula-language guide split into sections for the Edit Formula reference panel (task 5.6).</summary>
public sealed class FormulaGuideSectionsTests
{
    private const string Sample = """
        # Guide
        Intro text.
        ## Inputs
        - `{path}` reads an input
        | Name | Meaning |
        |---|---|
        | `min` | the lower limit |
        ```
        formula: {x} + 1
        ```
        """;

    [Fact]
    public void Headings_become_titles_and_list_and_table_rows_lose_their_markers()
    {
        var sections = FormulaGuideSections.Parse(Sample);

        Assert.Equal(new[] { "Guide", "Inputs" }, sections.Select(s => s.Title));
        Assert.Equal(new[] { "Intro text." }, sections[0].Lines);
        Assert.Equal(
            new[] { "{path} reads an input", "Name — Meaning", "min — the lower limit", "formula: {x} + 1" },
            sections[1].Lines);
    }

    [Fact]
    public void The_real_guide_yields_each_of_its_top_and_second_level_headings()
    {
        var headings = FormulaGuide.Markdown.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.StartsWith("# ", StringComparison.Ordinal) || l.StartsWith("## ", StringComparison.Ordinal))
            .Select(l => l.TrimStart('#').Replace("`", string.Empty).Trim())
            .ToList();
        var titles = FormulaGuideSections.Parse(FormulaGuide.Markdown).Select(s => s.Title).ToList();

        Assert.NotEmpty(headings);
        Assert.All(headings, h => Assert.Contains(h, titles));
    }

    [Fact]
    public void Empty_text_yields_no_sections()
    {
        Assert.Empty(FormulaGuideSections.Parse(string.Empty));
        Assert.Empty(FormulaGuideSections.Parse("  \r\n\t "));
        Assert.Empty(FormulaGuideSections.Parse(null!));
    }

    [Fact]
    public void No_odd_line_makes_the_parser_throw()
    {
        const string odd = "#\n## \n# \n-\n*\n|\n|---|\n||\n\\|\n```\n```\n```\n#####\n- - -\n`\n\t\n| a \\| b |\n```";

        Assert.Null(Record.Exception(() => FormulaGuideSections.Parse(odd)));
    }
}
