using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>The test card moved out of the testing dialog into its own view: the dialog must still draw one card per test.</summary>
public class TestEntryCardTests
{
    [AvaloniaFact]
    public void Readings_used_follow_inputs_and_applies_false_keeps_the_page_fillable()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var suite = Olympus_2.Tests.ViewModels.TestSessionEditorPagesTests.Suite();
        suite.TestList[0].Applies = "{data.p.t.pick.1} != \"A\"";
        suite.TestList[0].Inputs.Add(new() { Id = "x", Label = "Input" });
        var session = Olympus_2.Tests.ViewModels.TestSessionEditorPagesTests.Session();
        session.Results[0].Inputs["@p.t.pick#1"] = "A";
        var editor = Olympus_2.Tests.ViewModels.TestSessionEditorPagesTests.Open(site, unit, suite, session);
        var card = new TestEntryCard { DataContext = editor.Tests[0] };
        var window = new Window { Width = 1200, Height = 1000, Content = card };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            // Pages are entered on the Data Entry tab: the card shows the readings its formulas use, read-only, under its inputs.
            Assert.Empty(card.GetVisualDescendants().OfType<InputPageEntryView>());
            Assert.True(editor.Tests[0].HasReadingsUsed);
            Assert.False(editor.InputPages[0].IsReadOnly);
            var descendants = card.GetVisualDescendants().ToList();
            var input = descendants.OfType<TextBox>().First(t => t.DataContext is TestInputViewModel);
            var readings = descendants.OfType<StackPanel>().Single(p => p.Name == "ReadingsUsed");
            Assert.True(readings.IsEffectivelyVisible);
            Assert.True(descendants.IndexOf(input) < descendants.IndexOf(readings));
            Assert.Contains(descendants.OfType<TextBlock>(), t => t.Text?.Contains("Not applicable") == true);
            editor.Tests[0].NotPerformed = true; Dispatcher.UIThread.RunJobs();
            Assert.True(editor.InputPages[0].IsReadOnly);   // the test's own page locks on the Data Entry tab
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_testing_dialog_draws_one_test_card_per_test_with_its_readings()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment));
        var window = TestWindows.Show(new TestSessionEditorView { DataContext = editor }, 1400, 1100);

        var cards = window.GetVisualDescendants().OfType<TestEntryCard>().ToList();
        Assert.NotEmpty(cards);
        Assert.All(cards, c => Assert.True(c.Bounds.Width > 0 && c.Bounds.Height > 0, $"card bounds {c.Bounds}"));
        Assert.NotEmpty(cards[0].GetVisualDescendants().OfType<TextBox>());
        window.Close();
    }
}
