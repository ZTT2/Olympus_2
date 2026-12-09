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
                // The page opens on the unit register (EQM-01): its header holds Add Unit, Import, Export, Reload and Add Site.
                var register = view.GetVisualDescendants().OfType<EquipmentRegisterView>().Single();
                Assert.True(register.IsEffectivelyVisible);
                Assert.False(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);
                var header = register.GetVisualDescendants().OfType<PageHeader>().Single();
                var registerCommands = register.GetVisualDescendants().OfType<Button>().Select(b => (object?)b.Command)
                    .Concat(header.MenuItems.OfType<MenuItem>().Select(m => (object?)m.Command))
                    .Append(header.PrimaryCommand).Append(header.RefreshCommand).ToList();
                var r = page.Register!;
                foreach (var (command, name) in new (object, string)[]
                         {
                             (r.AddUnitCommand, "Add Unit"), (r.ImportCommand, "Import"), (r.ExportCommand, "Export"), (r.ReloadCommand, "Reload")
                         })
                    Assert.True(registerCommands.Any(c => ReferenceEquals(c, command)), name);
                Assert.Contains(header.MenuItems.OfType<MenuItem>(), m => Equals(m.Header, "Add Site…"));   // its command binds when the menu opens

                page.Reveal(site.SiteID, unit.id);
                Dispatcher.UIThread.RunJobs();
                Assert.False(register.IsEffectivelyVisible);
                Assert.True(view.GetVisualDescendants().OfType<SiteBand>().Single().IsEffectivelyVisible);

                var buttons = view.GetVisualDescendants().OfType<Button>().ToList();
                // A menu is read while it is open: its items take the page's DataContext (and so their commands) only then.
                List<object?> OpenMenu(Button button, System.Action<IReadOnlyList<object>>? check = null)
                {
                    var flyout = (MenuFlyout)button.Flyout!;
                    flyout.ShowAt(button);
                    Dispatcher.UIThread.RunJobs();
                    var entries = flyout.Items.Cast<object>().ToList();
                    var menuCommands = entries.OfType<MenuItem>().Select(m => (object?)m.Command).ToList();
                    check?.Invoke(entries);
                    flyout.Hide();
                    Dispatcher.UIThread.RunJobs();
                    return menuCommands;
                }

                var exportCommands = OpenMenu(buttons.Single(b => b.Flyout is MenuFlyout && Equals(ToolTip.GetTip(b), "Export to a spreadsheet (CSV)")));
                var more = buttons.Single(b => b.Flyout is MenuFlyout && Equals(ToolTip.GetTip(b), "More site actions"));
                // The band's "More site actions" menu: Delete last, after a separator, destructive, with an icon on every item.
                var moreCommands = OpenMenu(more, entries =>
                {
                    var delete = Assert.IsType<MenuItem>(entries[^1]);
                    Assert.Same(page.DeleteSelectedSiteCommand, delete.Command);
                    Assert.Contains("Destructive", delete.Classes);
                    Assert.IsType<Separator>(entries[^2]);
                    Assert.All(entries.OfType<MenuItem>(), m => Assert.NotNull(m.Icon));
                });
                var commands = buttons.Select(b => (object?)b.Command)
                    .Concat(exportCommands).Concat(moreCommands).ToList();
                bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

                // The site tools (picker and band), the units tools and the band's contact and switcher actions.
                Assert.True(Bound(page.EditSelectedSiteCommand), "Edit Site");
                Assert.True(Bound(page.DeleteSelectedSiteCommand), "Delete site");
                Assert.True(Bound(page.PlanSiteVisitCommand), "Plan Visit");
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

                // Edit Unit is a labelled button in the unit workspace's header, as in the approved sample.
                Assert.Contains(buttons, b => ReferenceEquals(b.Command, page.EditSelectedUnitCommand) && b.Classes.Contains("Outline")
                                              && b.Content is StackPanel);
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
                    "Retest failed tests", "Mark report sent", "Mark all signed as sent", "Mark acknowledged", "View report", "Export PDF…", "Email Report…", "Compare with signed version", "View suite", "Delete test…"
                }, items.Select(m => m.Header as string));
                Assert.All(items, m => Assert.NotNull(m.Icon));
                Assert.IsType<Separator>(menu.Items[^2]);
                Assert.Equal(vm.CanRetest, items[0].IsEnabled);
                Assert.Equal(vm.CanMarkSent, items[1].IsEnabled);
                Assert.Equal(vm.CanMarkAllSent, items[2].IsEnabled);
                Assert.Equal(vm.CanMarkAcknowledged, items[3].IsEnabled);
                Assert.Equal(vm.CanDeleteSession, items[9].IsEnabled);

                var commands = buttons.Select(b => b.Command).Concat(items.Select(m => m.Command)).ToList();
                menu.Hide();
                Dispatcher.UIThread.RunJobs();
                bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

                Assert.True(Bound(vm.NewTestCommand), "New Test");
                Assert.True(Bound(vm.StartFromLastCommand), "Start from Last");
                Assert.True(Bound(vm.OpenTestCommand), "Open");
                Assert.True(Bound(vm.SignCommand), "Sign");
                Assert.True(Bound(vm.RetestCommand), "Retest failed tests");
                Assert.True(Bound(vm.MarkSentCommand), "Mark report sent");
                Assert.True(Bound(vm.MarkAllSentCommand), "Mark all signed as sent");
                Assert.True(Bound(vm.MarkAcknowledgedCommand), "Mark acknowledged");
                Assert.True(Bound(vm.ViewReportCommand), "View report");
                Assert.True(Bound(vm.ExportReportCommand), "Export PDF");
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
