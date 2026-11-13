using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The testing dialog in trial mode (spec §8.4): the title, the hidden buttons, and nothing ever written.</summary>
public class TrialRunTests
{
    private static TestSessionEditorViewModel Open(Units unit, Sites site, SessionMode mode)
    {
        GlobalConfig.currentUser = null;
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        return new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment),
            mode: mode);
    }

    private static long Count(string table)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, $"SELECT COUNT(*) FROM {table}");
    }

    private static bool Shows(Window window, string caption) =>
        window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == caption && t.IsEffectivelyVisible);

    [AvaloniaFact]
    public void A_trial_run_has_its_own_title_and_mode()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();

        var editor = Open(unit, site, SessionMode.Trial);

        Assert.Equal("Trial run: nothing is saved", editor.Title);
        Assert.True(editor.IsTrial);
        Assert.Equal(SessionMode.Trial, editor.Mode);
        Assert.False(editor.ShowSessionActions);
        Assert.False(editor.ShowSaveDraft);
        Assert.False(editor.ShowComplete);
    }

    [AvaloniaFact]
    public void A_normal_dialog_keeps_its_title_and_its_actions()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();

        var editor = Open(unit, site, SessionMode.Normal);

        Assert.Equal("New Test", editor.Title);
        Assert.False(editor.IsTrial);
        Assert.Equal(SessionMode.Normal, editor.Mode);
        Assert.True(editor.ShowSessionActions);
        Assert.True(editor.ShowSaveDraft);
        Assert.True(editor.ShowComplete);
    }

    [AvaloniaFact]
    public void Typing_in_a_trial_run_does_not_count_as_unsaved_changes()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Open(unit, site, SessionMode.Trial);

        editor.Tests.First(t => t.Inputs.Count > 0).Inputs[0].Value = "1";

        Assert.False(editor.HasUnsavedChanges);
    }

    [AvaloniaFact]
    public async Task Save_draft_complete_export_and_the_crash_saver_write_nothing_in_a_trial_run()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Open(unit, site, SessionMode.Trial);
        var first = editor.Tests.First(t => t.Inputs.Count > 0);
        first.Inputs[0].Value = "1";
        var sessions = Count("TestSessions");
        var results = Count("TestResults");

        editor.SaveDraftCommand.Execute(null);
        editor.CompleteCommand.Execute(null);
        await editor.ExportPdfCommand.ExecuteAsync(null);
        var saved = editor.SaveDraftAfterError();
        var linked = editor.EnsureSessionSaved();

        Assert.Null(saved);
        Assert.False(linked);
        Assert.Null(editor.Result);
        Assert.Equal(sessions, Count("TestSessions"));
        Assert.Equal(results, Count("TestResults"));
        Assert.Equal(0L, Count("TestSessions"));
    }

    [AvaloniaFact]
    public void A_normal_dialog_does_save_a_draft()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Open(unit, site, SessionMode.Normal);

        editor.SaveDraftCommand.Execute(null);

        Assert.Equal(1L, Count("TestSessions"));
    }

    [AvaloniaFact]
    public void The_testing_dialog_in_trial_mode_draws_without_save_draft_complete_or_export_pdf()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Open(unit, site, SessionMode.Trial);
        var view = new TestSessionEditorView { DataContext = editor };
        var window = new Window { Width = 1400, Height = 1100, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
        Assert.NotEmpty(window.GetVisualDescendants().OfType<TestEntryCard>());
        Assert.True(Shows(window, "Trial run: nothing is saved"));
        Assert.True(Shows(window, "Close"));
        Assert.False(Shows(window, "Save Draft"));
        Assert.False(Shows(window, "Complete"));
        Assert.False(Shows(window, "Export PDF"));
        window.Close();
    }

    [AvaloniaFact]
    public void The_testing_dialog_in_normal_mode_still_shows_its_buttons()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Open(unit, site, SessionMode.Normal);
        var window = new Window { Width = 1400, Height = 1100, Content = new TestSessionEditorView { DataContext = editor } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(Shows(window, "Save Draft"));
        Assert.True(Shows(window, "Complete"));
        Assert.True(Shows(window, "Export PDF"));
        window.Close();
    }

    /// <summary>The image-series items of the dialog's Data menu (they were buttons on the Images tab), with the menu open.</summary>
    private static (MenuFlyout Menu, List<MenuItem> Items) ImageSeriesItems(Window window)
    {
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DataMenuButton");
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        menu.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var items = menu.Items.OfType<MenuItem>().Where(m => (m.Header as string)?.StartsWith("Add image series", StringComparison.Ordinal) == true).ToList();
        Assert.Equal(3, items.Count);
        return (menu, items);
    }

    [AvaloniaFact]
    public void A_trial_run_hides_the_buttons_that_link_image_series()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Open(unit, site, SessionMode.Trial);
        Assert.False(editor.CanLinkImages);
        var window = new Window { Width = 1400, Height = 1100, Content = new TestSessionEditorView { DataContext = editor } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var (menu, items) = ImageSeriesItems(window);

        Assert.All(items, m => Assert.False(m.IsVisible, m.Header as string));
        menu.Hide();
        window.Close();
    }

    [AvaloniaFact]
    public void A_normal_dialog_shows_the_buttons_that_link_image_series()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Open(unit, site, SessionMode.Normal);
        Assert.True(editor.CanLinkImages);
        var window = new Window { Width = 1400, Height = 1100, Content = new TestSessionEditorView { DataContext = editor } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var (menu, items) = ImageSeriesItems(window);

        Assert.All(items, m => Assert.True(m.IsVisible, m.Header as string));
        menu.Hide();
        window.Close();
    }
}
