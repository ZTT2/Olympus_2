using System.Linq;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The Shielding page's flow (UI redesign step 4.7a, the same as the Equipment Manager): the site picker first, then
///     the compact site band, the units, the designs and the design summary (floor plan, verifications with Open and a
///     "⋯" menu per row) with one Open Design and a "⋯" menu, as in the approved sample. Every action of the old page
///     is still bound, and a verification action needs its row (or a selected verification).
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
        var window = TestWindows.Show(view, 2200, 1300);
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

    /// <summary>The verifications list of the design summary: its row and the row's "⋯" menu.</summary>
    private static (Button Open, MenuFlyout Menu, VerificationListRow Row) VerificationRow(ShieldingView view, ShieldingViewModel page)
    {
        var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "VerificationRows");
        var row = Assert.Single(page.VerificationList);
        var buttons = list.GetVisualDescendants().OfType<Button>().ToList();
        var open = buttons.Single(b => ReferenceEquals(b.Command, page.OpenVerificationCommand));
        var more = buttons.Single(b => b.Flyout is MenuFlyout);
        return (open, (MenuFlyout)more.Flyout!, row);
    }

    [AvaloniaFact]
    public void Each_verification_row_has_Open_and_a_menu_and_the_row_is_the_selection()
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

            var (open, menu, row) = VerificationRow(view, page);
            Assert.Equal("Open", open.Content);
            Assert.Contains("Secondary", open.Classes);
            Assert.Same(row, open.CommandParameter);
            Assert.True(open.IsEffectivelyEnabled);   // a row's own action needs no other selection

            // Without a row (keyboard, no selection) the verification actions stay disabled (review finding 2).
            Assert.False(page.VerificationSelected);
            Assert.False(page.OpenVerificationCommand.CanExecute(null));
            Assert.False(page.ViewVerificationReportCommand.CanExecute(null));
            Assert.False(page.GenerateVerificationReportCommand.CanExecute(null));
            Assert.False(page.DeleteVerificationCommand.CanExecute(null));
            Assert.True(page.ViewVerificationReportCommand.CanExecute(row));
            Assert.True(page.GenerateVerificationReportCommand.CanExecute(row));

            menu.ShowAt(open);
            Dispatcher.UIThread.RunJobs();
            var entries = menu.Items.OfType<Control>().ToList();
            var items = entries.OfType<MenuItem>().ToList();
            Assert.Equal(new[] { "View report", "Save as PDF…", "Re-verify failed barriers…", "Delete verification…" }, items.Select(m => m.Header as string));
            Assert.Same(page.ViewVerificationReportCommand, items[0].Command);
            Assert.Same(page.GenerateVerificationReportCommand, items[1].Command);
            Assert.Same(page.DeleteVerificationCommand, items[^1].Command);
            Assert.All(items, m => Assert.Same(row, m.CommandParameter));
            Assert.All(items, m => Assert.NotNull(m.Icon));
            Assert.IsType<Separator>(entries[^2]);
            Assert.Contains("Destructive", items[^1].Classes);
            Assert.True(items[^1].IsEnabled);   // not signed
            menu.Hide();
            Dispatcher.UIThread.RunJobs();

            // A row's action makes that row the selected verification (here: Delete, which asks first).
            page.DeleteVerificationCommand.Execute(row);
            Assert.Same(row, page.SelectedVerification);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_band_units_designs_and_summary_follow_the_sample()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = AddDesignWithVerification(db);
        SiteContacts.Save(new SiteContact
        {
            SiteId = site.SiteID!.Value, Name = "Morgan Demo", Role = "Imaging Director", Phone = "(555) 010-3001", IsPrimary = true
        });
        var page = new ShieldingViewModel();
        var view = new ShieldingView { DataContext = page };
        var window = Show(view);
        try
        {
            OpenDesign(page, site, unit);
            Dispatcher.UIThread.RunJobs();

            // Site band: address, facility, the point of contact and phone, and the one-line design goals.
            Assert.Equal("Morgan Demo, Imaging Director", page.ContactText);
            Assert.Equal("(555) 010-3001", page.ContactPhone);
            Assert.Equal("Design goals (NCRP 147)", page.DesignGoalsTitle);
            Assert.Equal("Controlled 0.1 mGy/wk · Uncontrolled 0.02 mGy/wk", page.DesignGoalsLine);
            var band = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ShieldingSiteBand");
            var bandText = band.GetVisualDescendants().OfType<TextBlock>().Select(x => x.Text).ToList();
            Assert.Contains("All sites", bandText);
            Assert.Contains("Morgan Demo, Imaging Director", bandText);
            Assert.DoesNotContain("SHIELDING AT SITE", bandText);

            // Units: Unit / Serial / Room / Status; Designs: Design / Rev / Status / Verification / Modified, one row per design.
            Assert.Equal(new[] { "Unit", "Serial", "Room", "Status" }, Enumerable.Range(0, page.SourceUnit.Columns.Count).Select(i => page.SourceUnit.Columns[i].Header?.ToString()));
            Assert.Equal(new[] { "Design", "Rev", "Status", "Verification", "Modified" }, Enumerable.Range(0, page.SourceDesign.Columns.Count).Select(i => page.SourceDesign.Columns[i].Header?.ToString()));
            Assert.Equal(new[] { $"{unit.Make} {unit.Model}".Trim() }, GroupedRows.Items(page.UnitGroups).Select(u => $"{u.Make} {u.Model}".Trim()).Distinct());
            Assert.Single(page.DesignRows);

            // The verification chip follows the design's verifications (newest first).
            Assert.Equal("Not verified", ShieldingViewModel.VerificationSummary(System.Array.Empty<ShieldingVerification>()).Text);
            Assert.Equal(StatusBadgeCell.Neutral, ShieldingViewModel.VerificationSummary(System.Array.Empty<ShieldingVerification>(), "Draft").BadgeClass);
            var passed = new ShieldingVerification { Date = new System.DateTime(2026, 9, 28), Result = VerificationResults.Pass };
            var failed = new ShieldingVerification { Date = new System.DateTime(2026, 10, 1), Result = VerificationResults.Fail };
            Assert.Equal("Pass · 2026-09-28", ShieldingViewModel.VerificationSummary(new[] { passed }).Text);
            Assert.Equal("Fail · 2026-10-01", ShieldingViewModel.VerificationSummary(new[] { failed, passed }).Text);
            Assert.Equal(StatusBadgeCell.Bad, ShieldingViewModel.VerificationSummary(new[] { failed, passed }).BadgeClass);

            // Summary: the floor plan or its placeholder first, then the verifications (one row with Open), then Start Verification.
            var summary = view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "DesignSummaryScroller");
            Assert.True(summary.IsEffectivelyVisible);
            var (open, _, _) = VerificationRow(view, page);
            Assert.True(open.IsEffectivelyVisible);
            var start = view.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, page.NewVerificationCommand) && b.IsEffectivelyVisible);
            Assert.Contains("Secondary", start.Classes);
            Assert.Equal("Revision 1", page.DesignRevisionText);
        }
        finally
        {
            window.Close();
        }
    }

    private static void SignInPhysicist()
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
    }

    [AvaloniaFact]
    public void The_units_table_shows_each_units_due_state_as_a_status_chip()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = AddDesignWithVerification(db);
        var page = new ShieldingViewModel();
        var view = new ShieldingView { DataContext = page };
        var window = Show(view);
        try
        {
            OpenDesign(page, site, unit);
            Dispatcher.UIThread.RunJobs();

            // The same read and the same chip as the Equipment Manager's units: TestSchedule.Evaluate with the intervals.
            var listed = GroupedRows.Items(page.UnitGroups).Single(u => u.id == unit.id);
            var due = Olympus_2.Models.Testing.TestSchedule.Evaluate(listed, Olympus_2.Models.Testing.TestSchedule.GetIntervals(), System.DateTime.Today);
            var grid = view.GetVisualDescendants().OfType<TreeDataGrid>().Single(g => g.Name == "UnitGrid");
            var chip = Assert.Single(grid.GetVisualDescendants().OfType<Border>(),
                b => b.Classes.Contains("StatusBadge") && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == due.StateText));
            Assert.Contains(ShieldingViewModel.UnitStatusClass(due.State), chip.Classes);

            Assert.Equal(StatusBadgeCell.Fail, ShieldingViewModel.UnitStatusClass(Olympus_2.Models.Testing.DueState.Overdue));
            Assert.Equal(StatusBadgeCell.Fail, ShieldingViewModel.UnitStatusClass(Olympus_2.Models.Testing.DueState.NeverTested));
            Assert.Equal(StatusBadgeCell.Warning, ShieldingViewModel.UnitStatusClass(Olympus_2.Models.Testing.DueState.DueSoon));
            Assert.Equal(StatusBadgeCell.Pass, ShieldingViewModel.UnitStatusClass(Olympus_2.Models.Testing.DueState.UpToDate));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Opening_a_design_shows_the_editor_in_the_page_and_Back_returns_with_the_same_selection()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = AddDesignWithVerification(db);
        SignInPhysicist();
        var page = new ShieldingViewModel();
        var view = new ShieldingView { DataContext = page };
        var window = Show(view);
        try
        {
            OpenDesign(page, site, unit);
            Dispatcher.UIThread.RunJobs();
            var panes = view.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "OpenSiteContent");
            Assert.True(panes.IsEffectivelyVisible);
            Assert.Empty(view.GetVisualDescendants().OfType<ShieldingDesignEditorView>());

            // Open Design: the editor fills the page (the band and the three panes are hidden), no dialog, on the floor plan.
            page.ViewDesignCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var editor = Assert.IsType<ShieldingDesignEditorViewModel>(page.DesignEditor);
            Assert.True(page.IsDesignEditorOpen);
            Assert.Equal(ShieldingEditorMode.View, editor.Mode);
            var editorView = Assert.Single(view.GetVisualDescendants().OfType<ShieldingDesignEditorView>());
            Assert.True(editorView.IsEffectivelyVisible);
            Assert.False(panes.IsEffectivelyVisible);
            Assert.Empty(view.GetVisualDescendants().OfType<DialogHeader>());
            Assert.Equal(ShieldingDesignEditorViewModel.FloorplanTab, editor.SelectedTabIndex);
            Assert.True(editorView.GetVisualDescendants().OfType<FloorplanCanvas>().Single().IsEffectivelyVisible);
            Assert.Equal("Rad room", editor.HeaderTitle);

            // Back To Designs: the panes again, with the same site, unit and design selected.
            editorView.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_BackButton").Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(page.DesignEditor);
            Assert.True(panes.IsEffectivelyVisible);
            Assert.Empty(view.GetVisualDescendants().OfType<ShieldingDesignEditorView>());
            Assert.Equal(site.SiteID, page.SwitcherSite?.SiteID);
            Assert.Equal(unit.id, page.SourceUnit.RowSelection!.SelectedItem?.Item?.id);
            Assert.Equal("Rad room", page.SourceDesign.RowSelection!.SelectedItem?.Design.Name);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Saving_in_the_page_editor_returns_with_the_saved_design_selected()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = AddDesignWithVerification(db);
        SignInPhysicist();
        var page = new ShieldingViewModel();
        var view = new ShieldingView { DataContext = page };
        var window = Show(view);
        try
        {
            OpenDesign(page, site, unit);
            page.EditDesignCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var editor = Assert.IsType<ShieldingDesignEditorViewModel>(page.DesignEditor);
            editor.Notes = "Changed in the page editor";
            Assert.True(editor.HasUnsavedChanges);

            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(page.DesignEditor);
            Assert.Equal("Rad room", page.SourceDesign.RowSelection!.SelectedItem?.Design.Name);
            Assert.Equal("Changed in the page editor", page.DesignNotes);

            // New Design, then Back with something entered: it asks, and the page keeps the editor until answered.
            page.NewDesignCommand.Execute(null);
            var created = Assert.IsType<ShieldingDesignEditorViewModel>(page.DesignEditor);
            created.Name = "Second room";
            created.CancelCommand.Execute(null);
            Assert.True(created.IsConfirmingClose);
            Assert.Same(created, page.DesignEditor);
            created.DiscardAndClose();
            Assert.Null(page.DesignEditor);
            Assert.Single(page.DesignRows);
            Assert.Equal("Rad room", page.SourceDesign.RowSelection!.SelectedItem?.Design.Name);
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
            var picker = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "LensPanel");   // the designs at every site (SHD-01)
            var band = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ShieldingSiteBand");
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
            // Approve design… and Return with comments… show with an In Review design; Archive design… with an approved design,
            // Return to Draft… only for an administrator (D127).
            Assert.Equal(new[] { "Edit design", "View report", "Export PDF…", "Duplicate design…", "Revision history…", "Approve design…", "Return with comments…", "Archive design…", "Return to Draft…", "Delete design…" }, items.Select(m => m.Header as string));
            Assert.All(items, m => Assert.NotNull(m.Icon));
            Assert.IsType<Separator>(entries[^2]);
            Assert.Same(items[^1], entries[^1]);
            Assert.Contains("Destructive", items[^1].Classes);
            Assert.All(items, m => Assert.True(m.IsEnabled));
            var commands = buttons.Select(b => b.Command).Concat(items.Select(m => m.Command)).ToList();
            menu.Hide();
            Dispatcher.UIThread.RunJobs();

            // The verification row's own menu (View report, Save as PDF…, Delete verification…).
            var (rowOpen, rowMenu, _) = VerificationRow(view, page);
            rowMenu.ShowAt(rowOpen);   // at the row, whose data the items take as their parameter
            Dispatcher.UIThread.RunJobs();
            commands.AddRange(rowMenu.Items.OfType<MenuItem>().Select(m => m.Command));
            rowMenu.Hide();
            Dispatcher.UIThread.RunJobs();
            bool Bound(object command) => commands.Any(c => ReferenceEquals(c, command));

            // Every command bound in ShieldingView.axaml before the redesign (grep of Command="{Binding ...}").
            Assert.True(Bound(page.DeleteDesignCommand), "Delete design");
            Assert.True(Bound(page.DeleteVerificationCommand), "Delete verification");
            Assert.True(Bound(page.EditDesignCommand), "Edit design");
            Assert.True(Bound(page.GenerateReportCommand), "Export PDF (design)");
            Assert.True(Bound(page.GenerateVerificationReportCommand), "Save as PDF (verification)");
            var header = view.GetVisualDescendants().OfType<PageHeader>().Single();
            Assert.Same(page.LoadSourceCommand, header.RefreshCommand);   // Reload: the page header's ⋯ menu (F5)
            Assert.True(Bound(page.NewDesignCommand), "New Design");
            Assert.True(Bound(page.NewVerificationCommand), "Start Verification");
            Assert.True(Bound(page.OpenVerificationCommand), "Open verification");
            Assert.True(Bound(page.ViewDesignCommand), "Open Design");
            Assert.True(Bound(page.ViewDesignReportCommand), "View report (design)");
            Assert.True(Bound(page.ViewVerificationReportCommand), "View report (verification)");
            // The new flow.
            Assert.True(Bound(page.Lens.NewDesignCommand), "New Design (the page header, Ctrl+N)");
            Assert.True(Bound(page.ShowSitePickerCommand), "All sites");

            // One Primary on screen (SHD-02): New Design; Open Design is the row's Enter and a Secondary button in the summary.
            // Create buttons are labelled, never a bare "+".
            var open = buttons.Single(b => ReferenceEquals(b.Command, page.ViewDesignCommand));
            Assert.Contains("Secondary", open.Classes);
            Assert.Equal("New Design", Assert.Single(buttons, b => b.Classes.Contains("Primary") && b.IsEffectivelyVisible)
                .GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Last());
            Assert.DoesNotContain(buttons, b => b.Content is Lucide.Avalonia.LucideIcon
                                                && (ReferenceEquals(b.Command, page.NewDesignCommand) || ReferenceEquals(b.Command, page.NewVerificationCommand)));
        }
        finally
        {
            window.Close();
        }
    }
}
