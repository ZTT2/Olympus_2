using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Reporting;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The Equipment Manager's two levels (UI redesign step 4.2): the site picker first, then the site band, the units
///     and the unit workspace. A search result lands on its unit with the picker closed, going back to the picker keeps
///     the selection, and every action of the old page and of the Test Results toolbar is still bound somewhere.
/// </summary>
public class EquipmentManagerLayoutTests
{
    private static User Physicist() => new()
    {
        Username = "layout.test", FirstName = "Layout", LastName = "Test", AccessLevel = AccessLevels.Physicist, Role = "Test"
    };

    [AvaloniaFact]
    public void The_page_starts_on_the_site_picker_and_opening_a_site_closes_it()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var page = new EquipmentManagerViewModel();

        Assert.True(page.IsSitePickerOpen);
        page.OpenSelectedSiteCommand.Execute(null);   // nothing selected: stays on the picker
        Assert.True(page.IsSitePickerOpen);

        Assert.True(page.SelectSite(site.SiteID));
        Assert.True(page.IsSitePickerOpen);           // selecting a row alone does not leave the picker
        page.OpenSelectedSiteCommand.Execute(null);
        Assert.False(page.IsSitePickerOpen);
        Assert.True(page.IsSiteOpen);
        Assert.Equal("Alpha Clinic", page.SiteName);
    }

    [AvaloniaFact]
    public void A_search_result_opens_the_site_and_lands_on_the_unit_with_the_picker_closed()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (site, unit) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        GlobalConfig.currentUser = Physicist();
        try
        {
            var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.EquipmentManager
                ? new EquipmentManagerViewModel()
                : new PageViewModel { PageName = name }));

            home.OpenSearchHit(new SearchHit(SearchHit.Test, "Test", "", 1, site.SiteID, unit.id));

            var page = Assert.IsType<EquipmentManagerViewModel>(home.CurrentView);
            Assert.False(page.IsSitePickerOpen);
            Assert.Equal("Beta Clinic", page.SiteName);
            Assert.True(page.UnitSelected);
            Assert.Equal("SN-B", page.SelectedUnit?.SerialNumber);
            Assert.Equal(1, page.SelectedUnitTabIndex);   // a test result opens the Test Results tab
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Going_back_to_the_picker_keeps_the_site_and_unit_and_reopening_restores_them()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (site, unit) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        var page = new EquipmentManagerViewModel();
        page.Reveal(site.SiteID, unit.id, 2);

        page.ShowSitePickerCommand.Execute(null);

        Assert.True(page.IsSitePickerOpen);
        Assert.True(page.FacilitySelected);
        Assert.True(page.UnitSelected);
        Assert.Equal("SN-B", page.SelectedUnit?.SerialNumber);

        page.OpenSelectedSiteCommand.Execute(null);

        Assert.False(page.IsSitePickerOpen);
        Assert.Equal("Beta Clinic", page.SiteName);
        Assert.Equal("SN-B", page.SelectedUnit?.SerialNumber);
        Assert.Equal(2, page.SelectedUnitTabIndex);
    }

    [AvaloniaFact]
    public void The_site_switcher_opens_another_site_and_losing_the_site_goes_back_to_the_picker()
    {
        using var db = TestDatabase.Create();
        var (alpha, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        db.AddSiteAndUnit("Beta Clinic", "SN-B");
        var page = new EquipmentManagerViewModel();
        page.Reveal(alpha.SiteID);
        Assert.Same(page.SiteList.Single(s => s.SiteID == alpha.SiteID), page.SwitcherSite);

        page.SwitcherSite = page.SiteList.Single(s => s.Name == "Beta Clinic");

        Assert.False(page.IsSitePickerOpen);
        Assert.Equal("Beta Clinic", page.SiteName);
        Assert.Equal("Beta Clinic", page.SwitcherSite?.Name);

        page.SiteFilterString = "Alpha";   // the open site is filtered out: nothing to show in the band
        Assert.False(page.FacilitySelected);
        Assert.True(page.IsSitePickerOpen);
    }

    [AvaloniaFact]
    public void Every_action_the_page_had_is_still_bound_to_a_button_or_menu_item()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        GlobalConfig.currentUser = Physicist();
        try
        {
            var page = new EquipmentManagerViewModel();
            var view = new EquipmentManagerView { DataContext = page };
            var window = new Window { Width = 2200, Height = 1300, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var picker = view.GetVisualDescendants().OfType<TreeDataGrid>().Single(g => g.Name == "SiteDataGrid");
                Assert.True(picker.IsEffectivelyVisible);
                Assert.False(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);

                page.Reveal(site.SiteID, unit.id);
                Dispatcher.UIThread.RunJobs();
                Assert.False(picker.IsEffectivelyVisible);
                Assert.True(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);

                var buttons = view.GetVisualDescendants().OfType<Button>().ToList();
                var export = buttons.Single(b => b.Flyout is MenuFlyout && Equals(ToolTip.GetTip(b), "Export to a spreadsheet (CSV)"));
                var menu = (MenuFlyout)export.Flyout!;
                menu.ShowAt(export);
                Dispatcher.UIThread.RunJobs();
                var commands = buttons.Select(b => b.Command).Concat(menu.Items.OfType<MenuItem>().Select(m => m.Command)).ToList();
                menu.Hide();
                Dispatcher.UIThread.RunJobs();
                bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

                // The site tools (picker and band), the units tools and the band's contact and switcher actions.
                Assert.True(Bound(page.AddNewSiteCommand), "Add Site");
                Assert.True(Bound(page.EditSelectedSiteCommand), "Edit Site");
                Assert.True(Bound(page.DeleteSelectedSiteCommand), "Delete site");
                Assert.True(Bound(page.PlanSiteVisitCommand), "Plan Visit");
                Assert.True(Bound(page.LoadSourceCommand), "Reload");
                Assert.True(Bound(page.ClearSiteFilterCommand), "Clear site filter");
                Assert.True(Bound(page.OpenSelectedSiteCommand), "Open Site");
                Assert.True(Bound(page.ShowSitePickerCommand), "All Sites");
                Assert.True(Bound(page.ManageContactsCommand), "Manage contacts");
                Assert.True(Bound(page.AddNewUnitCommand), "Add Unit");
                Assert.True(Bound(page.EditSelectedUnitCommand), "Edit unit");
                Assert.True(Bound(page.DeleteSelectedUnitCommand), "Delete unit");
                Assert.True(Bound(page.ShowSiteSummaryCommand), "Site summary");
                Assert.True(Bound(page.ClearUnitFilterCommand), "Clear unit filter");
                Assert.True(Bound(page.ExportUnitsCsvCommand), "Export units");
                Assert.True(Bound(page.ExportResultsCsvCommand), "Export results");

                // Add buttons are labelled, never a bare "+".
                Assert.DoesNotContain(buttons, b => b.Content is LucideIcon && ReferenceEquals(b.Command, page.AddNewUnitCommand));
                Assert.DoesNotContain(buttons, b => b.Content is LucideIcon && ReferenceEquals(b.Command, page.AddNewSiteCommand));

                // The unit count uses the tile style, not the page title.
                Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
                    t => t.Classes.Contains("TileValue") && t.Text == page.TotalUnitCount.ToString());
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
    public void Every_action_the_Test_Results_toolbar_had_is_still_bound_to_a_button_or_the_Report_Delivery_menu()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = Physicist();
        try
        {
            var fixture = ReportFixtureSessions.Create().First();
            var vm = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
            vm.Load(fixture.Unit, fixture.Site);
            var panel = new UnitTestingPanel { DataContext = vm };
            var window = new Window { Width = 1200, Height = 700, Content = panel };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var buttons = panel.GetVisualDescendants().OfType<Button>().ToList();
                var delivery = buttons.Single(b => b.Name == "DeliveryMenuButton");
                Assert.True(delivery.IsEffectivelyVisible);
                var menu = Assert.IsType<MenuFlyout>(delivery.Flyout);
                menu.ShowAt(delivery);
                Dispatcher.UIThread.RunJobs();
                var items = menu.Items.OfType<MenuItem>().ToList();

                // Verb-first, sentence case, each with an icon; enabled by the same rules as the old buttons.
                Assert.Equal(new[] { "Mark sent", "Mark acknowledged" }, items.Select(m => m.Header as string));
                Assert.All(items, m => Assert.NotNull(m.Icon));
                Assert.Equal(vm.CanMarkSent, items[0].IsEnabled);
                Assert.Equal(vm.CanMarkAcknowledged, items[1].IsEnabled);

                var commands = buttons.Select(b => b.Command).Concat(items.Select(m => m.Command)).ToList();
                menu.Hide();
                Dispatcher.UIThread.RunJobs();
                bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

                Assert.True(Bound(vm.NewTestCommand), "New Test");
                Assert.True(Bound(vm.StartFromLastCommand), "Start from Last Test");
                Assert.True(Bound(vm.ViewSuiteCommand), "View Suite");
                Assert.True(Bound(vm.OpenTestCommand), "Open");
                Assert.True(Bound(vm.SignCommand), "Sign");
                Assert.True(Bound(vm.RetestCommand), "Retest Failed");
                Assert.True(Bound(vm.MarkSentCommand), "Mark Sent");
                Assert.True(Bound(vm.MarkAcknowledgedCommand), "Mark Acknowledged");
                Assert.True(Bound(vm.ViewReportCommand), "View Report");
                Assert.True(Bound(vm.ExportReportCommand), "Export PDF");
                Assert.True(Bound(vm.DeleteSessionCommand), "Delete");
                Assert.Contains(panel.GetVisualDescendants().OfType<CheckBox>(),
                    c => Equals(c.Content, "Internal Copy") && c.IsEffectivelyVisible);

                // One Primary action in the toolbar (New Test), and Delete alone at the far right.
                Assert.Single(buttons, b => b.Classes.Contains("Primary") && b.IsEffectivelyVisible);
                var delete = buttons.Single(b => ReferenceEquals(b.Command, vm.DeleteSessionCommand));
                Assert.Equal(1, Grid.GetColumn(delete));
                Assert.IsNotType<WrapPanel>(delete.GetVisualParent());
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
