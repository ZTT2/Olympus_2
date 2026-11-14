using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The Client Report Viewer on the Equipment Manager's two levels (UI redesign step 4.3), read-only: the site picker
///     first, then the shared site band, the units and the unit workspace with the shared details card. A client still
///     sees only its own sites, and every action the old page had is still bound.
/// </summary>
public class ClientReportViewerLayoutTests
{
    // The viewer's unit tabs: Details, Test Results, Performance, Reference Comparisons, Shielding Designs, Reports, Images.
    private const int DesignsTab = 4;
    private const int ReportsTab = 5;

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
        var window = new Window { Width = 2200, Height = 1300, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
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

                // The picker shows a card for each of the client's sites, and no Add card.
                Assert.True(page.IsSitePickerOpen);
                var picker = view.GetVisualDescendants().OfType<SitePicker>().Single();
                Assert.True(picker.IsEffectivelyVisible);
                Assert.Null(picker.AddCommand);
                Assert.Equal(mine, page.SiteList.Select(s => s.SiteID!.Value).ToHashSet());
                Assert.Equal(mine, GroupedRows.Items(page.SiteGroups).Select(s => s.SiteID!.Value).ToHashSet());
                Assert.Equal(mine, page.SiteCards.Select(c => c.Id).ToHashSet());
                var cardButtons = picker.GetVisualDescendants().OfType<Button>().Where(b => b.CommandParameter is SiteCard).ToList();
                Assert.Equal(mine, cardButtons.Select(b => ((SiteCard)b.CommandParameter!).Id).ToHashSet());
                Assert.DoesNotContain(picker.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("AddCard"));
                Assert.DoesNotContain(page.UnitList, u => u.SiteID == east.SiteID);

                // Opening a site: the band's switcher offers only the client's sites too.
                page.Reveal(north.SiteID);
                Dispatcher.UIThread.RunJobs();
                Assert.False(page.IsSitePickerOpen);
                var band = view.GetVisualDescendants().OfType<SiteBand>().Single();
                Assert.True(band.IsEffectivelyVisible);
                var switcher = band.GetVisualDescendants().OfType<ComboBox>().Single(c => Equals(ToolTip.GetTip(c), "Change site"));
                Assert.Equal(mine, switcher.Items.OfType<Sites>().Select(s => s.SiteID!.Value).ToHashSet());

                // Another account's site cannot be opened, neither by a jump nor through the switcher.
                page.Reveal(east.SiteID);
                Assert.NotEqual("East Imaging", page.SiteName);
                Assert.NotEqual(east.SiteID, page.SwitcherSite?.SiteID);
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
    public void The_page_uses_the_shared_site_band_and_details_card_and_every_old_action_is_still_bound()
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
                Assert.False(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);
                var commands = new List<object?>();
                void Collect() => commands.AddRange(view.GetVisualDescendants().OfType<Button>().Select(b => b.Command));
                Collect();   // the picker

                page.Reveal(site.SiteID, unit.id);
                Dispatcher.UIThread.RunJobs();
                Assert.True(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);
                var card = view.GetVisualDescendants().OfType<UnitDetailsCard>().Single();
                Assert.True(card.IsEffectivelyVisible);
                Assert.Equal("SN-N", card.Details?.SerialNumber);
                Collect();   // the band, the units and the Details tab

                page.SelectedUnitTabIndex = DesignsTab;
                Dispatcher.UIThread.RunJobs();
                Collect();
                page.SelectedUnitTabIndex = ReportsTab;
                Dispatcher.UIThread.RunJobs();
                Collect();

                bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

                // Every Command="{Binding ...}" of the page before the redesign.
                Assert.True(Bound(page.ClearSiteFilterCommand), "Clear site filter");
                Assert.True(Bound(page.ClearUnitFilterCommand), "Clear unit filter");
                Assert.True(Bound(page.ExportDoseReportCommand), "Export PDF (dose report)");
                Assert.True(Bound(page.ManageContactsCommand), "Contacts");
                Assert.True(Bound(page.ReloadCommand), "Reload");
                Assert.True(Bound(page.DesignsTab.ViewDesignReportCommand), "View Design Report");
                Assert.True(Bound(page.ReportsTab.ViewReportCommand), "View Report");
                // And the two levels' own navigation (a site card opens its site).
                Assert.True(Bound(page.OpenSiteCommand), "Site card");
                Assert.True(Bound(page.ShowSitePickerCommand), "All Sites");

                // Still read-only: none of the Equipment Manager's editing actions appear.
                Assert.False(Bound(page.AddNewSiteCommand));
                Assert.False(Bound(page.EditSelectedSiteCommand));
                Assert.False(Bound(page.DeleteSelectedSiteCommand));
                Assert.False(Bound(page.PlanSiteVisitCommand));
                Assert.False(Bound(page.AddNewUnitCommand));
                Assert.False(Bound(page.EditSelectedUnitCommand));
                Assert.False(Bound(page.DeleteSelectedUnitCommand));
                Assert.False(Bound(page.ReportsTab.AddReportCommand));

                // The same labels and classes as the Equipment Manager for the same actions.
                var buttons = view.GetVisualDescendants().OfType<Button>().ToList();
                Assert.Contains(buttons, b => ReferenceEquals(b.Command, page.ReportsTab.ViewReportCommand) && b.Classes.Contains("Outline"));
                var texts = view.GetVisualDescendants().OfType<TextBlock>().ToList();
                Assert.Contains(texts, t => t.Text == "Contacts");
                Assert.DoesNotContain(texts, t => t.Text == "All Contacts");

                // The page itself no longer uses the page title style (the dose report panel, a document of its own,
                // keeps its title).
                Assert.DoesNotContain(texts, t => t.Classes.Contains("PageTitle") && t.FindAncestorOfType<DoseReportPanel>() is null);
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
