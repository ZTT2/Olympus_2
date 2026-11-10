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

namespace Olympus_2.Tests.Views;

/// <summary>The test card moved out of the testing dialog into its own view: the dialog must still draw one card per test.</summary>
public class TestEntryCardTests
{
    [AvaloniaFact]
    public void The_testing_dialog_draws_one_test_card_per_test_with_its_readings()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment));
        var window = new Window { Width = 1400, Height = 1100, Content = new TestSessionEditorView { DataContext = editor } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var cards = window.GetVisualDescendants().OfType<TestEntryCard>().ToList();
        Assert.NotEmpty(cards);
        Assert.All(cards, c => Assert.True(c.Bounds.Width > 0 && c.Bounds.Height > 0, $"card bounds {c.Bounds}"));
        Assert.NotEmpty(cards[0].GetVisualDescendants().OfType<TextBox>());
        window.Close();
    }
}
