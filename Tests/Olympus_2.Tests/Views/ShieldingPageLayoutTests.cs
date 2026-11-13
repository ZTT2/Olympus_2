using System.Linq;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The Shielding page's flow (UI redesign step 4.7a, the same as the Equipment Manager): the site picker first, then
///     the site band, the units, the designs and the design summary with one Open Design and a "⋯" menu. Every action
///     of the old page is still bound, and the verification report actions follow the verification selection.
/// </summary>
public class ShieldingPageLayoutTests
{
    private static (Sites Site, Units Unit) AddDesignWithVerification(TestDatabase db, string siteName = "Alpha Clinic")
    {
        var (site, unit) = db.AddSiteAndUnit(siteName, "SN-" + siteName);
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad room", Revision = 1,
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = id, UnitId = unit.id!.Value, Notes = "Saved verification" });
        return (site, unit);
    }

    /// <summary>Selects the site, opens it, and selects its unit and the unit's first design.</summary>
    private static void OpenDesign(ShieldingViewModel page, Sites site, Units unit)
    {
        Assert.True(GroupedRows.Select(page.Source, page.SiteGroups, s => s.SiteID == site.SiteID));
        page.OpenSelectedSiteCommand.Execute(null);
        Assert.True(GroupedRows.Select(page.SourceUnit, page.UnitGroups, u => u.id == unit.id));
        page.SourceDesign.RowSelection!.SelectedIndex = new IndexPath(0);
    }

    private static Window Show(Control view)
    {
        var window = new Window { Width = 2200, Height = 1300, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void The_page_starts_on_the_site_picker_and_opening_a_site_closes_it()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var page = new ShieldingViewModel();

        Assert.True(page.IsSitePickerOpen);
        page.OpenSelectedSiteCommand.Execute(null);   // nothing selected: stays on the picker
        Assert.True(page.IsSitePickerOpen);

        Assert.True(GroupedRows.Select(page.Source, page.SiteGroups, s => s.SiteID == site.SiteID));
        Assert.True(page.IsSitePickerOpen);           // selecting a row alone does not leave the picker
        page.OpenSelectedSiteCommand.Execute(null);
        Assert.False(page.IsSitePickerOpen);
        Assert.True(page.IsSiteOpen);
        Assert.Equal("Alpha Clinic", page.SiteName);
        Assert.Same(page.SiteList.Single(s => s.SiteID == site.SiteID), page.SwitcherSite);
    }

    [AvaloniaFact]
    public void Going_back_to_the_picker_keeps_the_selection_and_the_switcher_opens_another_site()
    {
        using var db = TestDatabase.Create();
        var (alpha, unit) = AddDesignWithVerification(db);
        db.AddSiteAndUnit("Beta Clinic", "SN-B");
        var page = new ShieldingViewModel();
        OpenDesign(page, alpha, unit);
        Assert.True(page.DesignSelected);

        page.ShowSitePickerCommand.Execute(null);
        Assert.True(page.IsSitePickerOpen);
        Assert.True(page.FacilitySelected);
        Assert.True(page.UnitSelected);
        Assert.True(page.DesignSelected);

        page.OpenSelectedSiteCommand.Execute(null);
        Assert.False(page.IsSitePickerOpen);
        Assert.Equal("Alpha Clinic", page.SiteName);

        page.SwitcherSite = page.SiteList.Single(s => s.Name == "Beta Clinic");
        Assert.False(page.IsSitePickerOpen);
        Assert.Equal("Beta Clinic", page.SiteName);
        Assert.False(page.UnitSelected);

        page.SiteFilterString = "Alpha";   // the open site is filtered out: nothing to show in the band
        Assert.False(page.FacilitySelected);
        Assert.True(page.IsSitePickerOpen);
    }

    [AvaloniaFact]
    public void View_report_and_save_as_PDF_of_a_verification_follow_the_verification_selection_like_Open()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = AddDesignWithVerification(db);
        var page = new ShieldingViewModel();
        var view = new ShieldingView { DataContext = page };
        var window = Show(view);
        try
        {
            OpenDesign(page, site, unit);
            page.SelectedVerification = null;
            Dispatcher.UIThread.RunJobs();

            var buttons = view.GetVisualDescendants().OfType<Button>().ToList();
            Button For(ICommand command) => buttons.Single(b => ReferenceEquals(b.Command, command));
            var open = For(page.OpenVerificationCommand);
            var viewReport = For(page.ViewVerificationReportCommand);
            var savePdf = For(page.GenerateVerificationReportCommand);

            Assert.False(page.VerificationSelected);
            Assert.All(new[] { open, viewReport, savePdf }, b =>
            {
                Assert.False(b.IsEnabled);
                Assert.False(b.IsEffectivelyEnabled);
            });

            page.SelectedVerification = Assert.Single(page.VerificationList);
            Dispatcher.UIThread.RunJobs();

            Assert.True(page.VerificationSelected);
            Assert.All(new[] { open, viewReport, savePdf }, b =>
            {
                Assert.True(b.IsEnabled);
                Assert.True(b.IsEffectivelyEnabled);
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Every_action_the_page_had_is_still_bound_and_the_design_menu_follows_the_menu_standard()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = AddDesignWithVerification(db);
        var page = new ShieldingViewModel();
        var view = new ShieldingView { DataContext = page };
        var window = Show(view);
        try
        {
            var picker = view.GetVisualDescendants().OfType<TreeDataGrid>().Single(g => g.Name == "SiteDataGrid");
            var band = view.GetVisualDescendants().OfType<SiteBand>().Single();
            Assert.True(picker.IsEffectivelyVisible);
            Assert.False(band.IsEffectivelyVisible);

            OpenDesign(page, site, unit);
            Dispatcher.UIThread.RunJobs();
            Assert.False(picker.IsEffectivelyVisible);
            Assert.True(band.IsEffectivelyVisible);

            var buttons = view.GetVisualDescendants().OfType<Button>().ToList();
            var more = buttons.Single(b => b.Name == "DesignMoreButton");
            Assert.True(more.IsEffectivelyEnabled);
            var menu = Assert.IsType<MenuFlyout>(more.Flyout);
            menu.ShowAt(more);
            Dispatcher.UIThread.RunJobs();
            var entries = menu.Items.OfType<Control>().ToList();
            var items = entries.OfType<MenuItem>().ToList();

            // Verb-first, sentence case, an icon on every item, destructive last after a separator.
            Assert.Equal(new[] { "Edit design", "View report", "Export PDF…", "Delete design…" }, items.Select(m => m.Header as string));
            Assert.All(items, m => Assert.NotNull(m.Icon));
            Assert.IsType<Separator>(entries[^2]);
            Assert.Same(items[^1], entries[^1]);
            Assert.Contains("Destructive", items[^1].Classes);
            Assert.All(items, m => Assert.True(m.IsEnabled));

            var commands = buttons.Select(b => b.Command).Concat(items.Select(m => m.Command)).ToList();
            menu.Hide();
            Dispatcher.UIThread.RunJobs();
            bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

            // Every command bound in ShieldingView.axaml before the redesign (grep of Command="{Binding ...}").
            Assert.True(Bound(page.ClearSiteFilterCommand), "Clear Filter");
            Assert.True(Bound(page.DeleteDesignCommand), "Delete design");
            Assert.True(Bound(page.DeleteVerificationCommand), "Delete verification");
            Assert.True(Bound(page.EditDesignCommand), "Edit design");
            Assert.True(Bound(page.GenerateReportCommand), "Export PDF (design)");
            Assert.True(Bound(page.GenerateVerificationReportCommand), "Save as PDF (verification)");
            Assert.True(Bound(page.LoadSourceCommand), "Reload");
            Assert.True(Bound(page.NewDesignCommand), "New Design");
            Assert.True(Bound(page.NewVerificationCommand), "Start Verification");
            Assert.True(Bound(page.OpenVerificationCommand), "Open verification");
            Assert.True(Bound(page.ViewDesignCommand), "Open Design");
            Assert.True(Bound(page.ViewDesignReportCommand), "View report (design)");
            Assert.True(Bound(page.ViewVerificationReportCommand), "View report (verification)");
            // The new flow.
            Assert.True(Bound(page.OpenSelectedSiteCommand), "Open Site");
            Assert.True(Bound(page.ShowSitePickerCommand), "All Sites");

            // One Primary action in the design summary (Open Design); create buttons are labelled, never a bare "+".
            var open = buttons.Single(b => ReferenceEquals(b.Command, page.ViewDesignCommand));
            Assert.Contains("Primary", open.Classes);
            Assert.DoesNotContain(buttons, b => b.Content is Lucide.Avalonia.LucideIcon
                                                && (ReferenceEquals(b.Command, page.NewDesignCommand) || ReferenceEquals(b.Command, page.NewVerificationCommand)));
        }
        finally
        {
            window.Close();
        }
    }
}
