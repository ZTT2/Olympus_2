using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;

namespace Olympus_2.Tests.Views;

public class PageCsvExportViewTests
{
    [AvaloniaFact]
    public void A_table_header_has_an_Export_CSV_button_in_a_test_session()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = TestSessionEditorPagesTests.Open(site, unit, TestSessionEditorPagesTests.Suite(), TestSessionEditorPagesTests.Session());
        var page = editor.InputPages.First();
        var entry = new InputPageEntryView { DataContext = page };
        var view = new TestSessionEditorView { DataContext = editor, Content = entry };
        var window = new Window { Width = 1200, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var button = entry.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Export CSV…");
            Assert.True(button.IsEffectivelyVisible);
            Assert.Same(page.Tables[0].ExportCsvCommand, button.Command);
        }
        finally { window.Close(); }
    }

    /// <summary>The Data menu's Export input pages item (it was a button), with the menu open; the caller hides the menu.</summary>
    private static (MenuFlyout Menu, MenuItem Item) ExportInputPagesItem(TestSessionEditorView view, TestSessionEditorViewModel editor)
    {
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DataMenuButton");
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        menu.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        return (menu, menu.Items.OfType<MenuItem>().Single(m => ReferenceEquals(m.Command, editor.ExportInputPagesCommand)));
    }

    [AvaloniaFact]
    public void The_session_has_an_Export_Input_Pages_button_only_when_it_has_pages()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var withPages = TestSessionEditorPagesTests.Open(site, unit, TestSessionEditorPagesTests.Suite(), TestSessionEditorPagesTests.Session());
        var view = new TestSessionEditorView { DataContext = withPages };
        var window = new Window { Width = 1400, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var (menu, item) = ExportInputPagesItem(view, withPages);
            Assert.True(item.IsVisible);
            Assert.Equal("Export input pages…", item.Header);
            menu.Hide();
        }
        finally { window.Close(); }

        var noPages = new ResolvedSuite { Pages = Array.Empty<SuitePage>(), Tests = TestSessionEditorPagesTests.Suite().Tests };
        var empty = TestSessionEditorPagesTests.Open(site, unit, noPages, TestSessionEditorPagesTests.Session());
        var emptyView = new TestSessionEditorView { DataContext = empty };
        var emptyWindow = new Window { Width = 1400, Height = 1000, Content = emptyView };
        emptyWindow.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var (menu, item) = ExportInputPagesItem(emptyView, empty);
            Assert.False(item.IsVisible);
            menu.Hide();
        }
        finally { emptyWindow.Close(); }
    }

    [AvaloniaFact]
    public void A_view_outside_a_test_session_shows_no_export_buttons()
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page());
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.False(view.ExportAvailable);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(),
                b => b.Content as string == "Export CSV…" && b.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_dismissed_existing_files_dialog_gives_Cancel()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = TestSessionEditorPagesTests.Open(site, unit, TestSessionEditorPagesTests.Suite(), TestSessionEditorPagesTests.Session());
        var view = new TestSessionEditorView { DataContext = editor };
        var window = new Window { Width = 1400, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var choice = editor.ExistingFilesChooser!(new[] { "a-page-table.csv" });
            Dispatcher.UIThread.RunJobs();
            var prompt = Assert.IsType<ExistingFilesViewModel>(
                view.GetVisualDescendants().OfType<ExistingFilesView>().First().DataContext);
            editor.InnerDialog.Close(prompt);
            Dispatcher.UIThread.RunJobs();
            Assert.True(choice.IsCompleted);
            Assert.Equal(ExistingFileChoice.Cancel, choice.Result);
        }
        finally { window.Close(); }
    }
}
