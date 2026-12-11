using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The four list pages (Follow-ups, Test Equipment, Dosimetry, Resources) follow the sample's list-page pattern: no page
/// title block (the shell's top bar names the page), a list panel whose header carries the panel title, and a detail
/// panel beside it for the selected row with its actions in a footer. Whatever the page could do before is still bound
/// to a button or key.
/// </summary>
public class ListPageBindingTests
{
    private static void SignInPhysicist() =>
        GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.pages", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static Window Host(Control view)
    {
        var window = TestWindows.Show(view, 1600, 900);
        return window;
    }

    /// <summary>Every command bound to a button (hidden ones too) or a key binding anywhere in the view.</summary>
    private static List<object?> BoundCommands(Control view)
    {
        var buttons = view.GetLogicalDescendants().OfType<Button>().Concat(view.GetVisualDescendants().OfType<Button>()).Distinct();
        return buttons.Select(b => (object?)b.Command).Concat(view.KeyBindings.Select(k => (object?)k.Command)).ToList();
    }

    private static void AssertBound(IReadOnlyCollection<object?> bound, params (string Name, object Command)[] expected)
    {
        foreach (var (name, command) in expected)
            Assert.True(bound.Any(b => ReferenceEquals(b, command)), $"{name} is no longer bound to a button or key");
    }

    /// <summary>
    /// No page title block; the list panel's header names the page; a second panel (the detail pane) sits beside the
    /// list; the detail pane has a footer for the row's actions.
    /// </summary>
    private static void AssertListPagePattern(Control view, string title)
    {
        var texts = view.GetVisualDescendants().OfType<TextBlock>().ToList();
        Assert.DoesNotContain(texts, t => t.Classes.Contains("PageTitle") && t.IsEffectivelyVisible);
        Assert.Contains(texts, t => t.Text == title && t.Classes.Contains("PanelTitle"));
        Assert.True(view.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("Panel")) >= 2,
            "the list and its detail pane are two panels side by side");
        Assert.Contains(view.GetLogicalDescendants().OfType<Border>(), b => b.Classes.Contains("SectionFooter"));
    }

    /// <summary>The detail pane's footer is shown and holds a button with this label.</summary>
    private static void AssertFooterButton(Control view, string label)
    {
        var footer = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("SectionFooter") && b.IsEffectivelyVisible);
        Assert.Contains(footer.GetVisualDescendants().OfType<Button>(),
            b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == label));
    }

    [AvaloniaFact]
    public void Test_Equipment_has_the_page_header_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        SignInPhysicist();
        try
        {
            InstrumentManager.Save(new TestInstrument { Name = "Farmer chamber", Category = "Ion chamber", Make = "PTW", Model = "30013", SerialNumber = "ZZ-9" });
            var page = new TestEquipmentViewModel();
            var view = new TestEquipmentView { DataContext = page };
            var window = Host(view);
            try
            {
                // The page header (S1) and the filter bar (S2) replace the list panel's header (TEQ-01, TEQ-02).
                Assert.Equal("Test Equipment", Assert.Single(view.GetVisualDescendants().OfType<PageHeader>()).Title);
                Assert.Single(view.GetVisualDescendants().OfType<FilterBar>());
                AssertBound(BoundCommands(view),
                    ("Add Instrument", page.AddCommand), ("Clear all", page.Filters.ClearAllCommand), ("Next step", page.NextStepActionCommand),
                    ("Book", page.BookCommand));
                // F2, Delete and Enter on the list (Edit, Retire and Delete are also in the row menu and the action bar's ⋯ menu).
                var list = view.GetLogicalDescendants().OfType<Border>().First(b => ListShortcuts.GetEditCommand(b) is not null);
                Assert.Same(page.EditCommand, ListShortcuts.GetEditCommand(list));
                Assert.Same(page.DeleteCommand, ListShortcuts.GetDeleteCommand(list));
                Assert.Same(page.OpenCommand, ListShortcuts.GetOpenCommand(list));

                // The sample's columns and the row-end actions; Make / model, source / range and the calibration are in the detail pane.
                Assert.Equal(new[] { "Instrument", "Type", "Serial number", "Calibration due", "With", "Booked", "Status", "" },
                    Enumerable.Range(0, page.Source.Columns.Count).Select(i => page.Source.Columns[i].Header?.ToString()));

                GroupedRows.Select(page.Source, page.Groups, i => i.Name == "Farmer chamber");
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("Farmer chamber", page.SelectedHeading);
                Assert.NotNull(page.SelectedStatusChip);
                Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
                    t => t.Classes.Contains("PanelTitle") && t.Text == "Farmer chamber" && t.IsEffectivelyVisible);
                // The action bar's primary is the next step: no calibration is recorded yet (TEQ-07).
                Assert.Contains(view.GetVisualDescendants().OfType<Button>(),
                    b => b.Classes.Contains("Primary") && b.IsEffectivelyVisible
                         && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Record Calibration"));
                // Edit is a visible button on the action bar, not only in the ⋯ menu; Record Calibration shows as a secondary only
                // when it is not the primary (31 corrections, item 6).
                Assert.True(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "EditInstrumentButton") is { IsEffectivelyVisible: true } edit && ReferenceEquals(edit.Command, page.EditCommand));
                Assert.False(page.ShowsRecordCalibrationSecondary);
                Assert.Same(page.RecordCalibrationCommand, view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RecordCalibrationButton").Command);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Follow_ups_is_a_lens_with_a_page_header_and_filter_bar_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = Olympus_2.Tests.Integration.TestingTestData.CompleteSession(unit, new System.DateTime(2026, 11, 2));
        session.Results[0].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, System.DateTime.UtcNow);
        SignInPhysicist();
        try
        {
            var page = new FollowUpsViewModel();
            var view = new FollowUpsView { DataContext = page };
            var window = Host(view);
            try
            {
                Assert.Equal("Follow-ups", view.GetVisualDescendants().OfType<Olympus_2.Controls.PageHeader>().Single().Title);
                Assert.Single(view.GetVisualDescendants().OfType<Olympus_2.Controls.FilterBar>());
                AssertBound(BoundCommands(view), ("Insights", page.ToggleInsightsCommand), ("Sort headings", page.SortByCommand),
                    ("Open in Site Workspace (row)", page.OpenInSiteWorkspaceCommand));

                page.Selected = page.Items.Single();
                Dispatcher.UIThread.RunJobs();
                AssertBound(BoundCommands(view), ("Save", page.SaveCommand), ("Today", page.ToldTodayCommand));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Follow_ups_side_sheet_is_pushed_in_beside_the_list_only_while_a_follow_up_is_selected()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = Olympus_2.Tests.Integration.TestingTestData.CompleteSession(unit, new System.DateTime(2026, 11, 2));
        session.Results[0].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, System.DateTime.UtcNow);
        SignInPhysicist();
        try
        {
            var page = new FollowUpsViewModel();
            var view = new FollowUpsView { DataContext = page };
            var window = Host(view);
            try
            {
                var sheet = view.GetVisualDescendants().OfType<Olympus_2.Controls.SideSheet>().Single();
                Assert.False(sheet.IsOpen);   // never an empty "Select a follow-up" panel

                page.Selected = page.Items.Single();
                Dispatcher.UIThread.RunJobs();

                Assert.True(sheet.IsOpen);
                var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "FollowUpList");
                Assert.True(list.Bounds.Width > 0);
                Assert.True(Avalonia.VisualExtensions.TranslatePoint(list, new Avalonia.Point(list.Bounds.Width, 0), view)!.Value.X
                            <= Avalonia.VisualExtensions.TranslatePoint(sheet, new Avalonia.Point(0, 0), view)!.Value.X + 1, "the sheet pushes the list narrower, never over it");
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Dosimetry_has_the_page_header_an_action_bar_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        SignInPhysicist();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-7", PatientName = "Demo Patient, Devon", ExamType = DoseReport.Ct, Notes = "Checked twice." });
            var page = new DosimetryViewModel();
            var view = new DosimetryView { DataContext = page };
            var window = Host(view);
            try
            {
                // S1 page header: the title, the scope chip and one primary (New Dose Report); the list panel keeps its title.
                var header = view.GetVisualDescendants().OfType<PageHeader>().Single();
                Assert.Equal("Dosimetry", header.Title);
                Assert.Same(page.NewCommand, header.PrimaryCommand);
                Assert.Same(page.RefreshCommand, header.RefreshCommand);
                Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Dose Reports" && t.Classes.Contains("PanelTitle"));
                Assert.Single(view.GetVisualDescendants().OfType<FilterBar>());
                AssertBound(BoundCommands(view),
                    ("Edit", page.EditCommand), ("Export PDF…", page.ExportPdfCommand), ("Close", page.CloseDetailCommand));
                Assert.Contains(view.GetLogicalDescendants().OfType<Border>(), b => ReferenceEquals(ListShortcuts.GetDeleteCommand(b), page.DeleteCommand));
                Assert.Contains(view.KeyBindings, k => ReferenceEquals(k.Command, page.NewCommand)); // Ctrl+N
                Assert.Equal("1 of 1", page.ShownText);
                Assert.False(page.HasSelected);   // the detail pane waits for a selection (the detail-pane rule)

                GroupedRows.Select(page.Source, page.Groups, r => r.Report.PatientMrn == "MRN-7");
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("Demo Patient, Devon", page.SelectedHeading);
                var shown = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
                Assert.Contains("Exam type", shown);   // the additional details beyond the sample's four values
                Assert.Contains("Checked twice.", shown);
                // The action bar (DOS-05): Export PDF (primary) and Edit; Duplicate and Delete in its More menu; the Delete key still deletes.
                var bar = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("Tools") && b.IsEffectivelyVisible);
                var labels = bar.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Contains("Edit", labels);
                Assert.Contains("Export PDF…", labels);
                Assert.Contains(bar.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("Primary") && ReferenceEquals(b.Command, page.ExportPdfCommand));
                var more = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReportMoreButton");
                more.Flyout!.ShowAt(more);
                Dispatcher.UIThread.RunJobs();
                var menu = ((MenuFlyout)more.Flyout!).Items.OfType<MenuItem>().Select(i => i.Command).ToList();
                more.Flyout.Hide();
                Assert.Contains(page.DeleteCommand, menu);
                Assert.Contains(page.DuplicateCommand, menu);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Resources_has_a_View_switch_a_pushed_detail_pane_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        SignInPhysicist();
        try
        {
            ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Siemens", Model = "Ysio Max" });
            var page = new ResourceViewModel { IsSimpleView = true };
            var view = new ResourceView { DataContext = page };
            var window = Host(view);
            try
            {
                // The S1 page header (RES-01): the title, Reload in its ⋯ menu, one primary Add for both views.
                var header = view.GetVisualDescendants().OfType<Olympus_2.Controls.PageHeader>().Single();
                Assert.Equal("Resources", header.Title);
                Assert.Same(page.ReloadCommand, header.RefreshCommand);
                Assert.Same(page.AddCommand, header.PrimaryCommand);
                Assert.Single(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("ViewSwitch"));

                // The detail pane is pushed in only with a selection (the detail-pane rule).
                var tab = page.SelectedTab!;
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("DetailPane") && b.IsEffectivelyVisible);
                tab.ModelSource.RowSelection!.SelectedIndex = new Avalonia.Controls.IndexPath(0);
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("DetailPane") && b.IsEffectivelyVisible);
                AssertFooterButton(view, "Fill Missing Fields");
                AssertBound(BoundCommands(view), ("Open in Library", page.ShowInLibraryCommand), ("Close", tab.ClearSelectionCommand));

                tab.SelectedView = ResourceViewModel.ResourcesView;
                Dispatcher.UIThread.RunJobs();
                AssertBound(BoundCommands(view),
                    ("Add", page.AddCommand), ("Edit", tab.EditCommand), ("Delete", tab.DeleteCommand),
                    ("Clear Filter", tab.ClearFilterCommand),
                    ("Read", tab.ViewCommand), ("Open in Default App", tab.OpenFileCommand),
                    ("Show in Folder", tab.OpenFolderCommand), ("Open Web Page", tab.OpenUrlCommand));
                Assert.Equal("Add Document", page.AddText);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
