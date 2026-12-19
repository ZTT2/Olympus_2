using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.Controls;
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
///     The Equipment Manager's levels: the shared base view model's site picker and open site (still used by the Client Report
///     Viewer, tested through <see cref="SitePickerPage"/>), the unit register, and since EQM-04 a unit's tests in place of the old
///     site view (band, units pane, unit tabs). A search result opens the hub; every action of the Test Results toolbar is bound.
/// </summary>
public class EquipmentManagerLayoutTests
{
    /// <summary>The base view model without the register (as the Client Report Viewer uses it): site picker, then an open site.</summary>
    private sealed class SitePickerPage : EquipmentManagerViewModel;

    private static User Physicist() => new()
    {
        Username = "layout.test", FirstName = "Layout", LastName = "Test", AccessLevel = AccessLevels.Physicist, Role = "Test"
    };

    [AvaloniaFact]
    public void The_page_starts_on_the_site_picker_and_opening_a_site_closes_it()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var page = new SitePickerPage();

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
    public void A_test_search_result_opens_the_unit_on_its_Tests_tab_in_the_Site_Workspace()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (site, unit) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        GlobalConfig.currentUser = Physicist();
        try
        {
            var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.SiteWorkspace
                ? new SiteWorkspaceViewModel()
                : new PageViewModel { PageName = name }));

            home.OpenSearchHit(new SearchHit(SearchHit.Test, "Test", "", 1, site.SiteID, unit.id));
            Dispatcher.UIThread.RunJobs();

            // EQM-04: the Equipment Manager has no unit tabs; a test result opens the unit's Tests tab in the hub.
            var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
            Assert.True(page.IsUnitRecord);
            Assert.Equal(WorkspaceTabKind.Tests, page.SelectedTab?.Kind);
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
        var page = new SitePickerPage();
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
        var page = new SitePickerPage();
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
    public void The_register_holds_the_page_actions_and_a_unit_opens_on_its_tests()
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
                // The page opens on the unit register (EQM-01): its header holds Add Unit, Import, Export, Reload and Add Site.
                var register = view.GetVisualDescendants().OfType<EquipmentRegisterView>().Single();
                Assert.True(register.IsEffectivelyVisible);
                var header = register.GetVisualDescendants().OfType<PageHeader>().Single();
                var registerCommands = register.GetVisualDescendants().OfType<Button>().Select(b => (object?)b.Command)
                    .Concat(header.MenuItems.OfType<MenuItem>().Select(m => (object?)m.Command))
                    .Append(header.PrimaryCommand).Append(header.RefreshCommand).ToList();
                var r = page.Register!;
                foreach (var (command, name) in new (object, string)[]
                         {
                             (r.AddUnitCommand, "Add Unit"), (r.ImportCommand, "Import"), (r.ExportCommand, "Export"), (r.ReloadCommand, "Reload"),
                             (r.AddSiteCommand, "Add Site")
                         })
                    Assert.True(registerCommands.Any(c => ReferenceEquals(c, command)), name);
                Assert.DoesNotContain(header.MenuItems.OfType<MenuItem>(), m => Equals(m.Header, "Add Site…"));   // a visible button now (31 corrections, item 6)

                // EQM-04: no site band, units pane or unit tabs; a unit opened without the hub shows its tests and All Units.
                Assert.Empty(view.GetVisualDescendants().OfType<SiteBand>());
                page.Reveal(site.SiteID, unit.id);
                Dispatcher.UIThread.RunJobs();
                Assert.False(register.IsEffectivelyVisible);
                Assert.True(view.GetVisualDescendants().OfType<UnitTestingPanel>().Single().IsEffectivelyVisible);
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<TabControl>(), t => t.IsEffectivelyVisible && t.Classes.Contains("Strip"));
                var back = view.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, page.ShowSitePickerCommand));
                back.Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(register.IsEffectivelyVisible);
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
    public void Every_action_the_Test_Results_toolbar_had_is_still_bound_to_a_button_or_the_more_menu()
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
                var more = buttons.Single(b => b.Name == "TestMoreButton");
                Assert.True(more.IsEffectivelyVisible);
                var menu = Assert.IsType<MenuFlyout>(more.Flyout);
                menu.ShowAt(more);
                Dispatcher.UIThread.RunJobs();
                var items = menu.Items.OfType<MenuItem>().ToList();

                // Verb-first, sentence case, an icon on every item, the destructive one last after a separator.
                Assert.Equal(new[]
                {
                    "Retest failed tests", "Mark report sent", "Mark all signed as sent", "Mark acknowledged", "View report", "Interactive report", "Export PDF…", "Email Report…", "Share Report Link…", "Email Service Desk…", "Compare with signed version", "View suite",
                    "Import Past Results…", "Import Provider Report…", "Past Result Imports…", "Watch Live…", "Delete test…"
                }, items.Select(m => m.Header as string));
                Assert.All(items, m => Assert.NotNull(m.Icon));
                Assert.IsType<Separator>(menu.Items[^2]);
                Assert.Equal(vm.CanRetest, items[0].IsEnabled);
                Assert.Equal(vm.CanMarkSent, items[1].IsEnabled);
                Assert.Equal(vm.CanMarkAllSent, items[2].IsEnabled);
                Assert.Equal(vm.CanMarkAcknowledged, items[3].IsEnabled);
                Assert.Equal(vm.CanDeleteSession, items[^1].IsEnabled);
                Assert.Equal(vm.CanViewInteractiveReport, items[5].IsEnabled);

                var commands = buttons.Select(b => b.Command).Concat(items.Select(m => m.Command)).ToList();
                menu.Hide();
                Dispatcher.UIThread.RunJobs();
                bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

                Assert.True(Bound(vm.NewTestCommand), "New Test");
                Assert.True(Bound(vm.StartFromLastCommand), "Start from Last");
                Assert.True(Bound(vm.OpenTestCommand), "Open");
                Assert.True(Bound(vm.SignCommand), "Sign");
                Assert.True(Bound(vm.RetestCommand), "Retest failed tests");
                Assert.True(Bound(vm.ImportPastResultsCommand), "Import Past Results…");
                Assert.True(Bound(vm.ImportProviderReportCommand), "Import Provider Report…");
                Assert.True(Bound(vm.ShowPastResultImportsCommand), "Past Result Imports…");
                Assert.True(Bound(vm.MarkSentCommand), "Mark report sent");
                Assert.True(Bound(vm.MarkAllSentCommand), "Mark all signed as sent");
                Assert.True(Bound(vm.MarkAcknowledgedCommand), "Mark acknowledged");
                Assert.True(Bound(vm.ViewReportCommand), "View report");
                Assert.True(Bound(vm.ExportReportCommand), "Export PDF");
                Assert.True(Bound(vm.ShareReportLinkCommand), "Share Report Link…");
                Assert.True(Bound(vm.ViewSuiteCommand), "View suite");
                Assert.True(Bound(vm.DeleteSessionCommand), "Delete test");
                Assert.Contains(panel.GetVisualDescendants().OfType<CheckBox>(),
                    c => Equals(c.Content, "Internal Copy") && c.IsEffectivelyVisible);

                // Five controls in the row (New Test, Start from Last, Open, Sign, the menu), New Test the one Primary.
                var toolbar = panel.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "TestToolbar");
                var visible = toolbar.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b is not Avalonia.Controls.Primitives.ToggleButton).ToList(); // the Internal Copy check box is a ToggleButton
                Assert.True(visible.Count == 5, string.Join(", ", visible.Select(b => b.Name ?? b.Command?.GetType().Name ?? "?")));
                Assert.Single(buttons, b => b.Classes.Contains("Primary") && b.IsEffectivelyVisible);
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
    public void The_Result_and_Signed_cells_are_chips_and_a_draft_shows_a_Draft_chip()
    {
        static string? ChipClass(Control c) => c is Border b && b.Classes.Contains("StatusBadge")
            ? new[] { "Pass", "Fail", "Warning", "Neutral" }.FirstOrDefault(k => b.Classes.Contains(k)) : null;
        static string? ChipText(Control c) => (c as Border)?.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text
            ?? ((c as Border)?.Child as TextBlock)?.Text
            ?? (((c as Border)?.Child as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text);

        var pass = new Olympus_2.Models.Testing.TestSession { Status = "Complete", OverallResult = "Pass" };
        var fail = new Olympus_2.Models.Testing.TestSession { Status = "Complete", OverallResult = "Fail" };
        var other = new Olympus_2.Models.Testing.TestSession { Status = "Complete", OverallResult = "Incomplete" };
        var draft = new Olympus_2.Models.Testing.TestSession { Status = "Draft", OverallResult = "Pass" };
        Assert.Equal("Pass", ChipClass(UnitTestingViewModel.ResultChip(pass)));
        Assert.Equal("Fail", ChipClass(UnitTestingViewModel.ResultChip(fail)));
        Assert.Equal("Neutral", ChipClass(UnitTestingViewModel.ResultChip(other)));
        Assert.Equal("Neutral", ChipClass(UnitTestingViewModel.ResultChip(draft)));
        Assert.Equal("Draft", ChipText(UnitTestingViewModel.ResultChip(draft)));

        var unsigned = UnitTestingViewModel.SignedCell(pass);
        Assert.Equal("Warning", ChipClass(unsigned));
        Assert.Equal("Not signed", ChipText(unsigned));
        pass.SignedDate = new System.DateTime(2026, 1, 2);
        pass.SignedBy = "Dr Example";
        var signed = Assert.IsType<TextBlock>(UnitTestingViewModel.SignedCell(pass));
        Assert.Equal("Dr Example", signed.Text);
    }
}
