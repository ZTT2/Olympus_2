using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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
/// Publish is a screen of the Test Suites page, and it stays open after a publish (Add To Release), so the page must still refresh
/// when the Publish screen is left: by Back To Tests and Outline, or by the screen's Cancel/Close path (stage B4 follow-up).
/// </summary>
public sealed class PublishDismissTests
{
    private static async Task<(TestDatabase Db, TestSuitesViewModel Page, Window Window, PublishSuiteViewModel Publishing)> OpenAndPublishAsync()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var ct = SuiteManager.GetSuites().First(s => s.Modality == "CT");
        if (SuiteManager.GetDraft(ct.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        SuiteManager.CreateDraft(ct.Id, SuiteManager.GetLatestPublished(ct.Id)?.Id);
        var page = new TestSuitesViewModel();
        var window = new Window { Width = 1456, Height = 819, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == ct.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.State == SuiteStates.Draft);
        Dispatcher.UIThread.RunJobs();
        await page.OpenSuiteCommand.ExecuteAsync(null);

        page.PublishCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        // TST-08: Publish opens a side sheet beside the draft; the screen stays.
        Assert.True(page.IsPublishSheetOpen);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        var publishing = page.Publishing!;
        publishing.ChangeNote = "Dismiss test";
        foreach (var w in publishing.Warnings) w.IsAcknowledged = true;
        publishing.PublishCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(publishing.PublishedVersionNumber);
        return (db, page, window, publishing);
    }

    [AvaloniaFact]
    public async Task Back_after_a_publish_still_refreshes_the_page()
    {
        var (db, page, window, _) = await OpenAndPublishAsync();
        using (db)
        {
            Assert.NotNull(page.Draft);   // not refreshed yet: the publish sheet is still open

            await page.BackToSuiteCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(page.Draft);
            Assert.StartsWith("Published as version", page.List.Message);
            page.Dispose();
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task The_close_button_after_a_publish_refreshes_the_page_once()
    {
        var (db, page, window, publishing) = await OpenAndPublishAsync();
        using (db)
        {
            publishing.CancelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(page.Draft);
            Assert.StartsWith("Published as version", page.List.Message);
            page.Dispose();
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }
}
