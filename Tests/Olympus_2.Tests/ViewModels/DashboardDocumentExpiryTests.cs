using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Dashboard's Needs attention worklist lists site documents expired or expiring within 60 days; Open shows them on the site's Documents tab.</summary>
public class DashboardDocumentExpiryTests
{
    private static string SourceFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-dashboard-doc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Certificate.pdf");
        File.WriteAllText(path, "certificate");
        return path;
    }

    [AvaloniaFact]
    public void Expired_and_soon_documents_are_a_Site_documents_group_whose_Open_shows_the_document()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile();
        var today = DateTime.Today;
        try
        {
            int Add(string title, DateTime? expiry) =>
                SiteDocumentManager.Add(new SiteDocument
                {
                    SiteId = site.SiteID!.Value, Title = title, DocumentType = "Registration certificate", ExpiryDate = expiry
                }, source);
            var expired = Add("Old registration", today.AddDays(-3));
            Add("Accreditation", today.AddDays(45));
            Add("Far off", today.AddDays(200));
            Add("No expiry", null);

            var dashboard = new DashboardViewModel();
            var group = dashboard.WorklistGroups.Single(g => g.Kind == AttentionKind.DocumentExpiry);
            Assert.Same(group, dashboard.WorklistGroups.Last());                   // after the follow-ups
            Assert.Equal("Site documents (2)", group.Header);
            Assert.Equal(2, dashboard.DocumentExpiryTile.Count);
            Assert.DoesNotContain(dashboard.DocumentExpiryTile, dashboard.Tiles);  // no tile of its own

            var first = group.Items[0];
            Assert.Equal(("Old registration", "Expired", true), (first.Title, first.StateText, first.IsFail));
            Assert.Equal($"{site.Name} · Registration certificate", first.Detail);
            Assert.Equal($"Expired on {today.AddDays(-3).ToIsoDay()}", first.DueText);
            var second = group.Items[1];
            Assert.Equal(("Accreditation", "Expires in 45 days", false), (second.Title, second.StateText, second.IsFail));

            Assert.Equal(WorkAction.Open, first.Action);
            Assert.Equal("Open", first.ActionLabel);
            Assert.False(first.CanSchedule);
            var opened = new List<DashboardDestination>();
            dashboard.OpenRequested += opened.Add;
            dashboard.RunWorkActionCommand.Execute(first);
            Assert.Equal(new DashboardDestination(ApplicationPageNames.SiteWorkspace, site.SiteID, WorkspaceTab: WorkspaceTabKind.Documents,
                WorkspaceRow: "doc" + expired), Assert.Single(opened));

            // The shell opens the Site Workspace on the site's Documents tab with the document selected.
            var factory = new PageFactory(name => name switch
            {
                ApplicationPageNames.Dashboard => new DashboardViewModel(),
                ApplicationPageNames.SiteWorkspace => new SiteWorkspaceViewModel(),
                _ => new PageViewModel { PageName = name }
            });
            var home = new HomeViewModel(factory);
            home.OpenDashboardDestination(opened[0]);
            var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
            Assert.Equal(WorkspaceTabKind.Documents, page.SelectedTab?.Kind);
            Assert.Equal("doc" + expired, page.SelectedRow?.Key);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }

    [AvaloniaFact]
    public void Without_expiring_documents_there_is_no_Site_documents_group()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var dashboard = new DashboardViewModel();
            Assert.DoesNotContain(dashboard.WorklistGroups, g => g.Kind == AttentionKind.DocumentExpiry);
            Assert.Equal(0, dashboard.DocumentExpiryTile.Count);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
