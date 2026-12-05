using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>Redesign C1, stage 3: the View switch of Tests and Outline (Editor · Graph · Code) with one shared selection.</summary>
public sealed class DesignerViewsTests : AdminDatabaseTests
{
    private static SuiteDefinition Definition()
    {
        var shots = new PageTable
        {
            Id = "shots", Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "1", "2" } },
            Columns =
            {
                new PageColumn { Id = "mr", Label = "Exposure" },
                new PageColumn { Id = "mas", Label = "mAs" },
                new PageColumn { Id = "mrPerMas", Label = "mR/mAs", Kind = PageColumn.Calculated, Formula = "{row.mr} / {row.mas}" }
            }
        };
        return new SuiteDefinition
        {
            Pages = { new SuitePage { Id = "technique", Name = "Technique", Tables = { shots } } },
            Tests =
            {
                new SuiteTest { Id = "linearity", Name = "Linearity", Formula = "max({data.technique.shots.mrPerMas})" },
                new SuiteTest { Id = "summary", Name = "Summary", Formula = "{test.linearity.result} * 2" },
                new SuiteTest { Id = "lonely", Name = "Lonely", Formula = "1" }
            }
        };
    }

    [Fact]
    public void The_graph_links_typed_values_to_calculated_ones_to_tests_to_tests()
    {
        var graph = SuiteFormulaGraph.Build(Definition());

        Assert.Equal(GraphNodeKind.Calculated, graph.Node("technique.shots.mrPerMas")!.Kind);
        Assert.Equal(0, graph.Node("technique.shots.mr")!.Lane);
        Assert.Contains(("technique.shots.mr", "technique.shots.mrPerMas"), graph.Edges);
        Assert.Contains(("technique.shots.mrPerMas", "linearity"), graph.Edges);
        Assert.Contains(("linearity", "summary"), graph.Edges);
        Assert.Equal(3, graph.Node("summary")!.Lane);
        Assert.Equal(2, graph.Node("lonely")!.Lane);
        Assert.Equal(new[] { "summary" }, graph.UsedBy("linearity").Select(n => n.Id));
        Assert.Empty(graph.ReadsFrom("lonely"));
    }

    [Fact]
    public void A_cycle_of_calculated_items_ends_and_a_test_input_is_a_typed_node()
    {
        var d = Definition();
        d.Pages[0].Tables[0].Columns.Add(new PageColumn { Id = "loop", Kind = PageColumn.Calculated, Formula = "{row.loop} + 1" });
        d.Pages[0].Cells.Add(new PageCell { Id = "a", Kind = PageColumn.Calculated, Formula = "{data.technique.b}" });
        d.Pages[0].Cells.Add(new PageCell { Id = "b", Kind = PageColumn.Calculated, Formula = "{data.technique.a}" });
        d.Tests[2].Formula = "{data.technique.a} + max({data.technique.shots.loop})";
        d.Tests[2].Inputs.Add(new SuiteInput { Id = "x", Label = "Reading" });

        var graph = SuiteFormulaGraph.Build(d);

        Assert.Contains(("technique.b", "technique.a"), graph.Edges);
        Assert.Contains(("technique.a", "technique.b"), graph.Edges);
        Assert.DoesNotContain(("technique.shots.loop", "technique.shots.loop"), graph.Edges);
        Assert.Contains(("lonely:x", "lonely"), graph.Edges);
        Assert.Equal(GraphNodeKind.Reading, graph.Node("lonely:x")!.Kind);
    }

    private static async Task<TestSuitesViewModel> OpenAsync()
    {
        var suite = SuiteManager.GetSuites().First(s => s.Modality == "CT");
        if (SuiteManager.GetDraft(suite.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        await page.OpenSuiteCommand.ExecuteAsync(null);
        return page;
    }

    [AvaloniaFact]
    public async Task The_views_share_the_draft_selection()
    {
        using var page = await OpenAsync();
        var draft = page.Draft!;
        var second = draft.Definition.Tests[1];

        page.IsGraphView = true;
        Assert.Equal(DesignerView.Graph, page.DesignerView);
        Assert.NotNull(page.FormulaGraph);
        Assert.Equal(draft.SelectedTest!.Id, page.GraphSelectedId);

        page.GraphSelectedId = second.Id;
        Assert.Same(second, draft.SelectedTest);
        Assert.True(page.GraphSelectionIsTest);

        page.IsCodeView = true;
        Assert.Equal(draft.Definition.Tests.Count, page.CodeBlocks.Count);
        Assert.Same(second, Assert.Single(page.CodeBlocks, b => b.IsSelected).Test);
        page.SelectTestCommand.Execute(draft.Definition.Tests[0]);
        Assert.Same(draft.Definition.Tests[0], Assert.Single(page.CodeBlocks, b => b.IsSelected).Test);

        page.IsEditorView = true;
        Assert.Same(draft.Definition.Tests[0], draft.Editor!.Test);
    }

    [AvaloniaFact]
    public async Task The_graph_view_draws_a_box_per_node_and_a_click_selects()
    {
        using var page = await OpenAsync();
        var window = new Window { Width = 1600, Height = 900, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        page.IsGraphView = true;
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();

        var canvas = window.GetVisualDescendants().OfType<FormulaGraphCanvas>().Single();
        Assert.True(canvas.IsEffectivelyVisible);
        Assert.Equal(page.FormulaGraph!.Nodes.Count, canvas.Boxes.Count);
        Assert.False(window.GetVisualDescendants().OfType<TestEditorScroll>().Single().IsEffectivelyVisible);
        window.Close();
    }
}
