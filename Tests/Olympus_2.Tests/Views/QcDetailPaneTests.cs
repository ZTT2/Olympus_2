using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The QC page's detail pane (UI redesign step 4.4, then the day grid of option C): grid rows show state and marks
///     only, and the pane for the selected check holds its limits, units, today's value, Record, its trend and its
///     history. Recording behaves as it did in the row. Since the floor plan, the pane is in the details bar of the open
///     unit, so each test opens the site's unit first.
/// </summary>
public class QcDetailPaneTests
{
    private const string Judged = "Output constancy";
    private const string NotJudged = "Visual inspection";

    private static (TestDatabase Db, int JudgedId, int NotJudgedId) Setup()
    {
        var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (_, unit) = db.AddSiteAndUnit();
        var judged = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = Judged, Frequency = QcCheck.Daily, LowLimit = 1, HighLimit = 2, Units = "cGy",
            CreatedDate = DateTime.Today, WorkingDays = QcWorkingDays.EveryDay   // every day: the real clock's weekday doesn't matter
        });
        var notJudged = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = NotJudged, Frequency = QcCheck.Weekly, CreatedDate = DateTime.Today
        });
        GlobalConfig.currentUser = new User { UserId = 95, Username = "phys.pane", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        return (db, judged, notJudged);
    }

    private static (QualityControlView View, Window Window) Show(QualityControlViewModel page)
    {
        // The check's detail is in the floor plan's details bar: open the site's unit first.
        var keep = page.SelectedCheck;
        page.SelectedUnitChoice = page.UnitChoices.First(c => c.Unit is not null);
        if (keep is not null) page.SelectedCheck = page.Checks.FirstOrDefault(c => c.Check.Id == keep.Check.Id);
        var view = new QualityControlView { DataContext = page };
        var window = TestWindows.Show(view, 2200, 1300);
        return (view, window);
    }

    private static T Named<T>(Control view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static QcCheckRow Row(QualityControlViewModel page, int id) => page.Checks.Single(c => c.Check.Id == id);

    private static QcGridRow GridRow(QualityControlViewModel page, int id) => page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == id);

    [AvaloniaFact]
    public void Selecting_a_row_fills_the_pane_and_the_rows_hold_no_value_box()
    {
        var (db, judgedId, notJudgedId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page);
            try
            {
                var grid = Named<ItemsControl>(view, "GridUnitsList");

                GridRow(page, notJudgedId).SelectCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.Same(Row(page, notJudgedId), page.SelectedCheck);
                Assert.Equal(NotJudged, Named<TextBlock>(view, "DetailTitle").Text);
                Assert.Equal(Row(page, notJudgedId).LimitText, Named<TextBlock>(view, "DetailLimits").Text);

                GridRow(page, judgedId).SelectCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.Same(Row(page, judgedId), page.SelectedCheck);
                Assert.Equal(Judged, Named<TextBlock>(view, "DetailTitle").Text);
                Assert.Equal("1 to 2 cGy", Named<TextBlock>(view, "DetailLimits").Text);   // a labelled value, not hint text
                Assert.Equal("cGy", Named<TextBlock>(view, "DetailUnits").Text);
                Assert.True(Named<StackPanel>(view, "CheckDetails").IsEffectivelyVisible);
                Assert.False(Named<StackPanel>(view, "DetailEmptyState").IsEffectivelyVisible);

                // Rows show state and marks: no value box or Record button inside the grid.
                Assert.Empty(grid.GetVisualDescendants().OfType<TextBox>());
                Assert.NotEmpty(grid.GetVisualDescendants().OfType<QcDayStrip>());
                Assert.DoesNotContain(grid.GetVisualDescendants().OfType<Button>(),
                    b => page.Checks.Any(c => ReferenceEquals(b.Command, c.RecordCommand)));
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Record_in_the_pane_runs_the_rows_command_keeps_the_selection_and_updates_the_row()
    {
        var (db, judgedId, _) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page);
            try
            {
                page.SelectedCheck = Row(page, judgedId);
                Dispatcher.UIThread.RunJobs();
                Assert.True(page.SelectedCheck!.IsDue);

                Named<TextBox>(view, "ValueBox").Text = "1.5";
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("1.5", page.SelectedCheck!.Value);

                var record = Named<Button>(view, "RecordButton");
                Assert.Same(page.SelectedCheck!.RecordCommand, record.Command);
                record.Command!.Execute(record.CommandParameter);
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(judgedId, page.SelectedCheck?.Check.Id);   // selection stays on the same check
                Assert.True(Row(page, judgedId).IsDone);
                var history = Assert.Single(page.History);
                Assert.Equal((double?)1.5, history.Record.Value);
                Assert.Equal(QualityControl.Pass, history.Record.Status);
                Assert.True(string.IsNullOrEmpty(Named<TextBox>(view, "ValueBox").Text));   // the new row starts blank

                // An out-of-limit value is recorded as Fail, as before.
                Named<TextBox>(view, "ValueBox").Text = "3";
                Dispatcher.UIThread.RunJobs();
                Named<Button>(view, "RecordButton").Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(2, page.History.Count);
                Assert.Equal(QualityControl.Fail, page.History[0].Record.Status);
                Assert.Equal(judgedId, page.SelectedCheck?.Check.Id);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Enter_in_the_value_box_records_the_selected_check()
    {
        var (db, _, notJudgedId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page);
            try
            {
                page.SelectedCheck = Row(page, notJudgedId);
                Dispatcher.UIThread.RunJobs();
                var box = Named<TextBox>(view, "ValueBox");
                Assert.Contains(box.KeyBindings, k => new KeyGesture(Key.Enter).Equals(k.Gesture) && ReferenceEquals(k.Command, page.SelectedCheck!.RecordCommand));

                box.Focus();
                Dispatcher.UIThread.RunJobs();
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();

                Assert.Single(QualityControl.History(notJudgedId));   // not judged: blank records it as performed
                Assert.Equal(notJudgedId, page.SelectedCheck?.Check.Id);
                Assert.True(page.SelectedCheck!.IsDone);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void With_nothing_selected_the_pane_shows_its_empty_state()
    {
        var (db, _, _) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page);
            try
            {
                Assert.NotNull(page.SelectedCheck);
                page.SelectedCheck = null;
                Dispatcher.UIThread.RunJobs();

                Assert.True(Named<StackPanel>(view, "DetailEmptyState").IsEffectivelyVisible);
                Assert.False(Named<StackPanel>(view, "CheckDetails").IsEffectivelyVisible);
                Assert.False(Named<TextBox>(view, "ValueBox").IsEffectivelyVisible);
                Assert.False(Named<ListBox>(view, "HistoryList").IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Every_command_the_old_page_bound_is_still_bound_to_a_button_a_menu_a_key_or_a_list_shortcut()
    {
        var (db, judgedId, _) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var row = Row(page, judgedId);
            page.SelectedCheck = row;
            row.Value = "1.5";
            row.RecordCommand.Execute(null);   // a history row to carry the image commands
            var (view, window) = Show(page);
            try
            {
                var historyRow = Assert.Single(page.History);
                var controls = view.GetVisualDescendants().OfType<Control>().ToList();
                var buttons = controls.OfType<Button>().ToList();
                var bound = new List<ICommand?>();
                bound.AddRange(buttons.Select(b => b.Command));
                // Menu items get their commands once the menu is shown, so open each button's menu to read them.
                foreach (var button in buttons.Where(b => b.Flyout is MenuFlyout))
                {
                    var menu = (MenuFlyout)button.Flyout!;
                    menu.ShowAt(button);
                    Dispatcher.UIThread.RunJobs();
                    bound.AddRange(menu.Items.OfType<MenuItem>().Select(m => m.Command));
                    menu.Hide();
                    Dispatcher.UIThread.RunJobs();
                }
                bound.AddRange(controls.SelectMany(c => c.KeyBindings).Select(k => k.Command));
                bound.AddRange(controls.SelectMany(c => new[]
                {
                    ListShortcuts.GetAddCommand(c), ListShortcuts.GetEditCommand(c), ListShortcuts.GetOpenCommand(c),
                    ListShortcuts.GetReloadCommand(c)
                }));
                bool Bound(ICommand command) => bound.Any(c => ReferenceEquals(c, command));

                Assert.True(Bound(page.AddCheckCommand), "Add check");
                Assert.True(Bound(page.EditCheckCommand), "Edit check");
                // Retire moved into the check side sheet's ⋯ menu (QC-06): QcSheetTests covers it.
                Assert.True(Bound(page.LoadUnitsCommand), "Reload");
                Assert.True(Bound(page.AddStandardChecksCommand), "Add Standard Checks");
                Assert.True(Bound(page.SelectedCheck!.RecordCommand), "Record");
                Assert.True(Bound(historyRow.OpenImagesCommand), "Open images");
                Assert.True(Bound(historyRow.AttachFilesCommand), "Attach image series from DICOM files or a ZIP…");
                Assert.True(Bound(historyRow.AttachFolderCommand), "Attach image series from a folder…");

                // Enter in the value box still records, and the list keys are unchanged.
                var box = Named<TextBox>(view, "ValueBox");
                Assert.Contains(box.KeyBindings, k => new KeyGesture(Key.Enter).Equals(k.Gesture) && ReferenceEquals(k.Command, page.SelectedCheck!.RecordCommand));
                var checklist = controls.Single(c => ReferenceEquals(ListShortcuts.GetAddCommand(c), page.AddCheckCommand));
                Assert.Same(page.EditCheckCommand, ListShortcuts.GetEditCommand(checklist));
                Assert.Same(page.EditCheckCommand, ListShortcuts.GetOpenCommand(checklist));
                Assert.Same(page.LoadUnitsCommand, ListShortcuts.GetReloadCommand(checklist));

                // Add Check (Ctrl+N) is also in the single-unit view's header.
                Assert.Same(page.AddCheckCommand, Named<Button>(view, "AddCheckButton").Command);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }
}
