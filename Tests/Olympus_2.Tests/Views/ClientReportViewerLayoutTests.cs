using System.Collections.Generic;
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
using Xunit;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The Client Report Viewer (wave 7, CRV-01..10), read-only: the page header with the site scope chip, the site picker
///     only while no site is open, then the site tabs with the units and the unit's client tabs. A client still sees only its
///     own sites, and every action the old page had is still reachable.
/// </summary>
public class ClientReportViewerLayoutTests
{
    // The viewer's unit tabs (CRV-09): Overview, Test reports, Documents (reports and shielding designs), Images, Trends, Protocols.
    private const int DocumentsTab = ClientReportViewerViewModel.DocumentsTab;

    // Test set-up: accounts are created with nobody signed in (only administrators may add accounts).
    private static User AddAccount(string username, int level)
    {
        var signedIn = GlobalConfig.currentUser;
        GlobalConfig.currentUser = null;
        try
        {
            var id = UserManager.AddUser(new User { Username = username, FirstName = username, AccessLevel = level }, "test-pass");
            return UserManager.GetUser(id)!;
        }
        finally
        {
            GlobalConfig.currentUser = signedIn;
        }
    }

    private static Window Show(Control content)
    {
        var window = TestWindows.Show(content, 2200, 1300);
        return window;
    }

    [AvaloniaFact]
    public void A_client_sees_only_its_own_sites_in_the_picker_and_the_site_switcher()
    {
        using var db = TestDatabase.Create();
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South Hospital", "SN-S");
        var (east, _) = db.AddSiteAndUnit("East Imaging", "SN-E");
        var client = AddAccount("client", AccessLevels.Client);
        ClientAccess.SetSites(client.UserId, new[] { north.SiteID!.Value, south.SiteID!.Value });
        GlobalConfig.currentUser = client;
        try
        {
            var page = new ClientReportViewerViewModel();
            var view = new ClientReportViewerView { DataContext = page };
            var window = Show(view);
            try
            {
                var mine = new HashSet<int> { north.SiteID!.Value, south.SiteID!.Value };

                // Two sites and none opened before: the picker shows a card for each of the client's sites, and no Add card.
                Assert.True(page.IsSitePickerOpen);
                var picker = view.GetVisualDescendants().OfType<SitePicker>().Single();
                Assert.True(picker.IsEffectivelyVisible);
                Assert.Null(picker.AddCommand);
                Assert.Equal(mine, page.SiteList.Select(s => s.SiteID!.Value).ToHashSet());
                Assert.Equal(mine, page.SiteCards.Select(c => c.Id).ToHashSet());
                Assert.DoesNotContain(picker.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("AddCard"));
                Assert.DoesNotContain(page.UnitList, u => u.SiteID == east.SiteID);

                // Opening a site: the header's scope chip offers only the client's sites too.
                page.Reveal(north.SiteID);
                Dispatcher.UIThread.RunJobs();
                Assert.False(page.IsSitePickerOpen);
                var switcher = view.GetVisualDescendants().OfType<ComboBox>().Single(c => Equals(ToolTip.GetTip(c), "Change site"));
                Assert.True(switcher.IsEffectivelyVisible);
                Assert.Equal(mine, switcher.Items.OfType<Sites>().Select(s => s.SiteID!.Value).ToHashSet());

                // Another account's site cannot be opened, neither by a jump nor through the switcher.
                page.Reveal(east.SiteID);
                Assert.NotEqual("East Imaging", page.SiteName);
                page.SwitcherSite = east;
                Assert.NotEqual("East Imaging", page.SiteName);
                Assert.NotEqual(east.SiteID, page.SwitcherSite?.SiteID);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_only_site_opens_at_once_and_every_old_action_is_still_reachable()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var client = AddAccount("client", AccessLevels.Client);
        ClientAccess.SetSites(client.UserId, new[] { site.SiteID!.Value });
        GlobalConfig.currentUser = client;
        try
        {
            var page = new ClientReportViewerViewModel();
            var view = new ClientReportViewerView { DataContext = page };
            var window = Show(view);
            try
            {
                // CRV-02: one site, so no picker.
                Dispatcher.UIThread.RunJobs();
                Assert.True(page.IsSiteOpen);
                var header = view.GetVisualDescendants().OfType<PageHeader>().Single();
                Assert.Equal("Client Report Viewer", header.Title);
                Assert.Same(page.RequestVisitCommand, header.PrimaryCommand);   // CRV-01: Request a visit, Ctrl+N

                var commands = new List<object?>(header.MenuItems.OfType<MenuItem>().Select(m => m.Command));
                void Collect() => commands.AddRange(view.GetVisualDescendants().OfType<Button>().Select(b => b.Command));

                page.Reveal(site.SiteID, unit.id);
                Dispatcher.UIThread.RunJobs();
                var card = view.GetVisualDescendants().OfType<UnitDetailsCard>().Single();
                Assert.True(card.IsEffectivelyVisible);
                Assert.Equal("SN-N", card.Details?.SerialNumber);
                Assert.True(view.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, page.RequestRetestCommand)).IsEffectivelyVisible);
                Collect();

                page.SelectedUnitTabIndex = DocumentsTab;
                Dispatcher.UIThread.RunJobs();
                Collect();
                page.SiteTabIndex = ClientReportViewerViewModel.DoseReportsSiteTab;
                Dispatcher.UIThread.RunJobs();
                Collect();
                page.SiteTabIndex = ClientReportViewerViewModel.ContactsSiteTab;
                Dispatcher.UIThread.RunJobs();
                Assert.True(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);   // the site's facts moved here

                bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));
                Assert.True(Bound(page.ExportDoseReportCommand), "Export PDF (dose report)");
                Assert.Contains(header.MenuItems.OfType<MenuItem>(), m => Equals(m.Header, "Contacts"));   // the header menu's; its command binds when the menu opens
                Assert.Contains(header.MenuItems.OfType<MenuItem>(), m => Equals(m.Header, "All my sites"));   // the header menu's; its command binds when the menu opens
                Assert.True(Bound(page.DesignsTab.ViewDesignReportCommand), "View design report");
                Assert.True(Bound(page.ReportsTab.ViewReportCommand), "View report");
                Assert.True(Bound(page.RequestRetestCommand), "Request a retest");

                // Still read-only: none of the Equipment Manager's editing actions appear.
                Assert.False(Bound(page.AddNewSiteCommand));
                Assert.False(Bound(page.EditSelectedSiteCommand));
                Assert.False(Bound(page.DeleteSelectedSiteCommand));
                Assert.False(Bound(page.AddNewUnitCommand));
                Assert.False(Bound(page.EditSelectedUnitCommand));
                Assert.False(Bound(page.DeleteSelectedUnitCommand));
                Assert.False(Bound(page.ReportsTab.AddReportCommand));
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
