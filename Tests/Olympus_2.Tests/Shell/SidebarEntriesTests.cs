using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Shell;

/// <summary>
/// The sidebar lists each page once. Before, an administrator who had changed the order of the sidebar pages (Settings ›
/// Sidebar pages) saw the supervised trainee's Equipment Manager item at the end of Physics tools as well.
/// </summary>
public class SidebarEntriesTests
{
    private static List<string> Shown(Window window) =>
        window.GetVisualDescendants().OfType<ShadUI.SidebarItem>().Where(i => i.IsEffectivelyVisible)
            .Select(i => i.Content as string ?? ToolTip.GetTip(i) as string ?? "").Where(t => t.Length > 0).ToList();

    private static void Settle()
    {
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Every_sidebar_entry_shows_once_with_and_without_a_custom_order()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        int? layoutOwner = null;
        try
        {
            HomeViewModel? home = null;
            PageFactory? factory = null;
            factory = new PageFactory(name => name switch
            {
                ApplicationPageNames.Login => new LoginViewModel(),
                ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
                _ => new PageViewModel { PageName = name }
            });
            var main = new MainViewModel(factory);
            main.LoginCommand.Execute(new[] { "Admin", "Admin" });
            var window = new MainWindow { Width = 1400, Height = 1600, DataContext = main };
            window.Show();
            Settle();
            if (main.CurrentPage is HomeViewModel h1) { h1.IsPracticeExpanded = true; h1.IsPhysicsToolsExpanded = true; h1.IsEducationExpanded = true; Settle(); }

            var shown = Shown(window);
            Assert.Contains("Equipment Manager", shown);
            Assert.True(shown.Count == shown.Distinct().Count(), string.Join(", ", shown));

            var id = GlobalConfig.currentUser!.UserId!.Value;
            layoutOwner = id;
            Assert.True(SidebarLayoutStore.Default.SaveAndNotify(id, new SidebarLayout { Order = ["ReportTemplates", "DicomViewer"] }));
            Settle();
            shown = Shown(window);
            Assert.True(shown.Count == shown.Distinct().Count(), string.Join(", ", shown));

            // Sign out and in again, and a moment with no view model on the window (the idle lock, a reload)
            main.LogoutCommand.Execute(null);
            Settle();
            main.LoginCommand.Execute(new[] { "Admin", "Admin" });
            Settle();
            if (main.CurrentPage is HomeViewModel h2) { h2.IsPracticeExpanded = true; h2.IsPhysicsToolsExpanded = true; h2.IsEducationExpanded = true; Settle(); }
            shown = Shown(window);
            Assert.True(shown.Count == shown.Distinct().Count(), "again: " + string.Join(", ", shown));
            window.DataContext = null;
            Settle();
            shown = Shown(window);
            Assert.True(shown.Count == shown.Distinct().Count(), "no context: " + string.Join(", ", shown));
            window.DataContext = main;
            Settle();
            shown = Shown(window);
            Assert.True(shown.Count == shown.Distinct().Count(), "back: " + string.Join(", ", shown));
            Assert.Contains("Report Templates", shown);   // administrator pages still show
            Assert.Contains("Equipment Manager", shown);
            window.Close();
        }
        finally
        {
            if (layoutOwner is { } owner) SidebarLayoutStore.Default.Save(owner, new SidebarLayout());   // the store is shared by the tests of this process
            GlobalConfig.currentUser = null;
        }
    }
}
