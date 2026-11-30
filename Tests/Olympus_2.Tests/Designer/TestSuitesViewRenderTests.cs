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

public class TestSuitesDraftLayoutTests
{
    [AvaloniaFact]
    public async Task The_draft_editor_gets_a_usable_height_at_a_laptop_window_size()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var ct = Olympus_2.Models.Testing.Suites.SuiteManager.GetSuites().First(s => s.Modality == "CT");
        Olympus_2.Models.Testing.Suites.SuiteManager.CreateDraft(ct.Id, Olympus_2.Models.Testing.Suites.SuiteManager.GetLatestPublished(ct.Id)?.Id);
        var vm = new TestSuitesViewModel();
        var window = new Window { Width = 1456, Height = 819, Content = vm };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        vm.List.SelectedSuite = vm.List.Suites.First(s => s.Id == ct.Id);
        vm.List.SelectedVersion = vm.List.Versions.First(v => v.State == Olympus_2.Models.Testing.Suites.SuiteStates.Draft);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.NotNull(vm.Draft);
        await vm.ShowScreenCommand.ExecuteAsync(Olympus_2.ViewModels.SuiteScreen.Outline);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var test = vm.Draft!.Tests.First();
        vm.Draft!.SelectedTest = test;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        // The Outline screen fills the window: its pane follows the window height, with no fixed height.
        var draftPane = window.GetVisualDescendants().OfType<SuiteDraftPane>().First();
        Assert.True(draftPane.Bounds.Height >= 400, $"draft pane height {draftPane.Bounds.Height}");

        // The test editor is on the Edit Test screen, opened from the outline.
        await vm.OpenTestCommand.ExecuteAsync(test);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var editor = window.GetVisualDescendants().OfType<TestEditorPane>().First(e => e.IsEffectivelyVisible);
        Assert.True(editor.Bounds.Height >= 300, $"test editor height {editor.Bounds.Height}");
        window.Close();
    }
}

public class TestSuitesNoDraftLayoutTests
{
    [AvaloniaFact]
    public void Without_a_draft_the_suite_cards_use_the_available_height()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var vm = new TestSuitesViewModel();
        var window = new Window { Width = 1456, Height = 819, Content = vm };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        vm.List.SelectedVersion = null;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Draft);

        var list = window.GetVisualDescendants().OfType<SuiteListPane>().First();
        Assert.True(list.Bounds.Height >= 450, $"suite list height {list.Bounds.Height}");
        window.Close();
    }
}
