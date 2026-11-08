using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

public class FormulaGuideTests
{
    public static IEnumerable<object[]> ExampleData() => FormulaGuide.Examples.Select(e => new object[] { e });

    [Fact]
    public void Markdown_is_embedded_and_starts_with_title()
    {
        Assert.StartsWith("# Olympus formula language", FormulaGuide.Markdown);
    }

    [Fact]
    public void Examples_are_found_and_count_at_least_15()
    {
        Assert.True(FormulaGuide.Examples.Count >= 15, $"Only {FormulaGuide.Examples.Count} examples found in the guide");
    }

    [Theory]
    [MemberData(nameof(ExampleData))]
    public void Every_example_parses(string example)
    {
        var result = FormulaParser.Parse(example);
        Assert.True(result.Ok, $"{example} → {(result.Errors.Count > 0 ? result.Errors[0].Message : "no node")}");
    }

    [Fact]
    public void Every_function_in_FormulaFunctions_All_has_a_guide_description()
    {
        foreach (var function in FormulaFunctions.All)
        {
            var description = FormulaGuide.DescriptionFor(function.Name);
            Assert.False(string.IsNullOrWhiteSpace(description), $"The guide has no row for {function.Name}");
        }
    }

    [Fact]
    public void Every_guide_function_exists_in_FormulaFunctions()
    {
        var names = FormulaGuide.FunctionNames;
        Assert.NotEmpty(names);
        foreach (var name in names)
            Assert.True(FormulaFunctions.TryGet(name, out _), $"The guide describes {name}, which is not in FormulaFunctions");
    }
}
