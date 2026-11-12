using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>A list's empty state stays hidden while the page's load error banner shows, so the page never says both "failed" and "nothing here".</summary>
public class EmptyStateLoadErrorTests
{
    private static bool EmptyStateShown(Control view, string text) =>
        view.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.Text != null && t.Text.StartsWith(text) && t.IsEffectivelyVisible);

    [AvaloniaFact]
    public void FollowUps_hides_its_empty_state_while_the_first_load_has_failed()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { UserId = 96, Username = "phys.empty", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        try
        {
            db.RenameTable("TestIssues", "TestIssues_x");
            var page = new FollowUpsViewModel();
            var view = new FollowUpsView { DataContext = page };
            var window = new Window { Width = 1280, Height = 800, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.True(page.Loading.HasError);
            Assert.True(page.HasNoItems);
            Assert.Contains(view.GetVisualDescendants().OfType<LoadErrorBanner>(), b => b.IsVisible);
            Assert.False(EmptyStateShown(view, "No open follow-ups"));

            db.RenameTable("TestIssues_x", "TestIssues");
            page.Loading.RetryCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(page.Loading.HasError);
            Assert.True(EmptyStateShown(view, "No open follow-ups"));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
