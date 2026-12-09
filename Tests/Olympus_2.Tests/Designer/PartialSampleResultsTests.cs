using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// TST-05: an edit on the test form works out again only the edited test and the tests that read it (through the formula graph);
/// any other edit works out every test. Validation still covers the whole suite.
/// </summary>
public sealed class PartialSampleResultsTests : AdminDatabaseTests
{
    public override void Dispose()
    {
        SuiteDraftViewModel.SampleResultsEnabled = false;
        base.Dispose();
    }

    private static SuiteDefinition Definition() => new()
    {
        Tests =
        {
            new SuiteTest { Id = "base", Name = "Base", Formula = "3" },
            new SuiteTest { Id = "double", Name = "Double", Formula = "{test.base.result} * 2" },
            new SuiteTest { Id = "top", Name = "Top", Formula = "{test.double.result} + 1" },
            new SuiteTest { Id = "lonely", Name = "Lonely", Formula = "1" }
        }
    };

    [Fact]
    public void The_graph_follows_readers_and_what_a_test_reads_through_other_tests()
    {
        var graph = SuiteFormulaGraph.Build(Definition());

        Assert.Equal(new[] { "double", "top" }, graph.TestsReading("base").Order());
        Assert.Equal(new[] { "base", "double" }, graph.TestsReadBy("top").Order());
        Assert.Empty(graph.TestsReading("lonely"));
        Assert.Empty(graph.TestsReadBy("lonely"));
    }

    [AvaloniaFact]
    public void A_partial_pass_gives_the_same_chips_as_a_whole_one_for_the_tests_it_works_out()
    {
        var definition = Definition();
        var all = SuiteSampleResults.Compute(definition, "CT");
        var some = SuiteSampleResults.Compute(definition, "CT", ["top"]);

        Assert.Equal(["top"], some.Keys);
        Assert.Equal(all["top"], some["top"]);   // "base" and "double" were in the trial dialog, so "top" is not Not performed
    }

    [AvaloniaFact]
    public void A_test_form_edit_works_out_only_that_test_and_its_readers()
    {
        SuiteDraftViewModel.SampleResultsEnabled = true;
        var draft = new SuiteDraftViewModel(0, Definition()) { CountResults = _ => (0, 0) };
        Assert.Equal(4, draft.LastSamplePassSize);
        var before = draft.SampleResults["lonely"];

        draft.SelectedTest = draft.Definition.Find("double");
        draft.Editor!.Formula = "{test.base.result} * 4";
        Assert.Equal(2, draft.LastSamplePassSize);   // double and top
        Assert.Same(before, draft.SampleResults["lonely"]);
        Assert.Equal(4, draft.SampleResults.Count);

        draft.SelectedTest = draft.Definition.Find("lonely");
        draft.Editor!.Formula = "5";
        Assert.Equal(1, draft.LastSamplePassSize);
    }

    [AvaloniaFact]
    public void A_structure_edit_works_out_every_test()
    {
        SuiteDraftViewModel.SampleResultsEnabled = true;
        var draft = new SuiteDraftViewModel(0, Definition()) { CountResults = _ => (0, 0) };
        draft.AddTestCommand.Execute(null);
        Assert.Equal(5, draft.LastSamplePassSize);
    }
}
