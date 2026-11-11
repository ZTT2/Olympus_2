using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;

namespace Olympus_2.Tests.Views;

public class PageConflictViewTests
{
    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(3)]
    public void Distinct_versions_have_one_keep_button_each_and_resolution_hides_the_view(int count)
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestSessionEditorPagesTests.Session();
        session.Results[0].Inputs["@p.c"] = "1";
        session.Results[1].Inputs["@p.c"] = "2";
        session.Results.Add(new() { TestId = "same", Inputs = new() { ["@p.c"] = "1" } });
        if (count == 3) session.Results.Add(new() { TestId = "former", Inputs = new() { ["@p.c"] = "3" } });
        var editor = TestSessionEditorPagesTests.Open(site, unit, TestSessionEditorPagesTests.Suite(true), session);
        var host = new TestSessionEditorView { DataContext = editor };
        var window = new Window { Width = 1400, Height = 1100, Content = host };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var view = Assert.Single(host.GetVisualDescendants().OfType<PageConflictView>());
            var buttons = view.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is PageConflictVersion).ToList();
            Assert.Equal(count, buttons.Count);
            if (count == 2) Assert.Equal(new[] { "Keep This", "Keep Other" }, buttons.Select(b => b.Content));
            Assert.True(buttons[1].Command!.CanExecute(buttons[1].CommandParameter));
            buttons[1].Command!.Execute(buttons[1].CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.HasPageConflicts);
            Assert.DoesNotContain(host.GetVisualDescendants().OfType<PageConflictView>(), v => v.IsEffectivelyVisible);
            Assert.Equal("2", editor.InputPages[0].Cells[0].Text);
        }
        finally { window.Close(); }
    }
}
