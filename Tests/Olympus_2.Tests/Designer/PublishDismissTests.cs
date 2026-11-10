using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// The publish dialog stays open after a publish (Add To Release…), so the page must still refresh when the dialog is dismissed
/// with Escape instead of its Close button (stage B4 follow-up).
/// </summary>
public sealed class PublishDismissTests
{
    private static (TestDatabase Db, TestSuitesViewModel Page, Window Window, PublishSuiteViewModel Dialog) OpenAndPublish()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var suites = new SuiteManager();
        var ct = suites.GetSuites().First(s => s.Modality == "CT");
        if (suites.GetDraft(ct.Id) is { } old) suites.DeleteDraft(old.Id);
        suites.CreateDraft(ct.Id, suites.GetLatestPublished(ct.Id)?.Id);
        var page = new TestSuitesViewModel();
        var window = new Window { Width = 1456, Height = 819, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        page.List.SelectedVersion = page.List.Versions.First(v => v.State == SuiteStates.Draft);
        Dispatcher.UIThread.RunJobs();

        page.PublishCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var dialog = window.GetVisualDescendants().OfType<PublishSuiteView>().Select(v => v.DataContext).OfType<PublishSuiteViewModel>().Single();
        dialog.ChangeNote = "Dismiss test";
        foreach (var w in dialog.Warnings) w.IsAcknowledged = true;
        dialog.PublishCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(dialog.PublishedVersionNumber);
        return (db, page, window, dialog);
    }

    [AvaloniaFact]
    public void Escape_after_a_publish_still_refreshes_the_page()
    {
        var (db, page, window, dialog) = OpenAndPublish();
        using (db)
        {
            Assert.NotNull(page.Draft);   // not refreshed yet: the dialog is still open

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(page.Draft);
            Assert.StartsWith("Published as version", page.List.Message);
            page.Dispose();
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_close_button_after_a_publish_refreshes_the_page_once()
    {
        var (db, page, window, dialog) = OpenAndPublish();
        using (db)
        {
            dialog.CancelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(page.Draft);
            Assert.StartsWith("Published as version", page.List.Message);
            page.Dispose();
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }
}
