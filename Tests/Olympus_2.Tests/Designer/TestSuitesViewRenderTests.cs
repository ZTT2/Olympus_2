using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>Shows the Test Suites page in a real window, because opening its view model alone does not prove it draws anything.</summary>
public class TestSuitesViewRenderTests
{
    [AvaloniaFact]
    public void The_page_draws_its_tabs_and_panes_when_shown()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var vm = new TestSuitesViewModel();
        var window = new Window { Width = 1600, Height = 900, Content = vm };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<TestSuitesView>().SingleOrDefault();
        Assert.NotNull(view);
        Assert.NotEmpty(view!.GetVisualDescendants().OfType<TabControl>());
        Assert.NotEmpty(view.GetVisualDescendants().OfType<SuiteListPane>());
        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
        view.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex = 1;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.NotEmpty(view.GetVisualDescendants().OfType<Olympus_2.Views.Designer.ReleasesPane>());
        window.Close();
    }
}
