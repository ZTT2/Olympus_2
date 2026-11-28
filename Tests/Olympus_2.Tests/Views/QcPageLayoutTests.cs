using Avalonia;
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
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The QC page (option C, two weeks at a glance) laid out at a laptop and a desktop size: everything has room, the
///     page has one Primary button, only the grid scrolls sideways (inside its own panel), and the single-unit view
///     puts the wide detail under the grid. Escape goes back to every unit.
/// </summary>
public class QcPageLayoutTests
{
    private static (TestDatabase Db, int CheckId) Setup()
    {
        var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        for (var i = 2; i <= 6; i++)
            EquipmentManager.AddUnit(new Units
            {
                SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = $"SN-{i}", Room = $"{i}",
                Department = "Radiology"
            });
        var check = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, LowLimit = 1, HighLimit = 2, Units = "cGy",
            CreatedDate = DateTime.Today.AddDays(-30)
        });
        for (var d = 1; d <= 20; d++) QualityControl.Record(check, DateTime.Today.AddDays(-d), d % 7 == 0 ? 3 : 1.5, "Tech");
        GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.layout", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        return (db, check);
    }

    private static (QualityControlView View, Window Window) Show(QualityControlViewModel page, double width, double height)
    {
        var view = new QualityControlView { DataContext = page };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, window);
    }

    private static T Named<T>(Control view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void AssertLaidOut(QualityControlView view, Window window)
    {
        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0);
        Assert.True(view.Bounds.Width <= window.Width + 0.5, $"the page is {view.Bounds.Width} wide in a {window.Width} window");
        Assert.True(view.Bounds.Height <= window.Height + 0.5, $"the page is {view.Bounds.Height} high in a {window.Height} window");
        foreach (var name in new[] { "Band", "GridPanel", "DetailPane" })
        {
            var part = Named<Border>(view, name);
            Assert.True(part.Bounds.Width > 0 && part.Bounds.Height > 0, $"{name} has no room");
            var right = part.TranslatePoint(new Point(part.Bounds.Width, 0), view)!.Value.X;
            Assert.True(right <= view.Bounds.Width + 0.5, $"{name} ends at {right}, past the page's {view.Bounds.Width}");
        }

        var primaries = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("Primary") && b.IsEffectivelyVisible).ToList();
        var primary = Assert.Single(primaries);
        Assert.Equal("RecordButton", primary.Name);
        Assert.True(Named<QcTrendChart>(view, "TrendChart").Bounds.Height > 0);
    }

    [AvaloniaTheory]
    [InlineData(1366, 768)]
    [InlineData(1920, 1080)]
    public void The_page_fits_the_window_with_one_primary_button_and_the_grid_scrolls_inside_its_panel(double width, double height)
    {
        var (db, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId).SelectCommand.Execute(null);
            var (view, window) = Show(page, width, height);
            try
            {
                Assert.NotNull(page.SelectedCheck);
                AssertLaidOut(view, window);
                Assert.Equal(6, page.GridUnits.Count);
                Assert.Equal(QcDayGrid.TwoWeeks, Named<QcDayHeader>(view, "DayHeader").Days!.Count);

                // The grid scrolls sideways inside its own panel; the page itself never does (checked above).
                var rows = Named<ScrollViewer>(view, "RowsScroll");
                Assert.True(rows.Viewport.Width <= Named<Border>(view, "GridPanel").Bounds.Width + 0.5);

                page.SelectedUnitChoice = page.UnitChoices.First(c => c.Unit is not null && c.Unit.Unit.Modality == Modalities.XRayRoom);
                Dispatcher.UIThread.RunJobs();
                Assert.True(view.IsSingleUnitLayout);
                AssertLaidOut(view, window);
                Assert.Equal(QcDayGrid.FourWeeks, Named<QcDayHeader>(view, "DayHeader").Days!.Count);
                var detail = Named<QualityControlDetailView>(view, "DetailArea");
                var grid = Named<QualityControlGridView>(view, "GridArea");
                Assert.True(detail.TranslatePoint(new Point(0, 0), view)!.Value.Y >= grid.TranslatePoint(new Point(0, grid.Bounds.Height), view)!.Value.Y - 0.5,
                    "the wide detail sits under the grid");
                Assert.True(detail.Bounds.Width > view.Bounds.Width * 0.9, "the detail spans the page in the single-unit view");
                Assert.True(detail.IsWide);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Escape_goes_back_to_every_unit_from_the_single_unit_view()
    {
        var (db, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId).SelectCommand.Execute(null);
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                var selected = page.SelectedCheck?.Check.Id;
                page.GridUnits.First(u => u.Unit.Unit.id == page.SelectedUnit?.Unit.id).OpenCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(page.IsSingleUnit);
                var back = Named<Button>(view, "AllUnitsButton");
                Assert.True(back.IsEffectivelyVisible);
                Assert.Same(page.ShowAllUnitsCommand, back.Command);

                Assert.True(back.IsFocused, "the way back takes the focus when the single-unit view opens");
                Assert.False(Named<DialogHost>(view, "DialogLayer").IsDialogOpen(), "no dialog is open");
                // Raised on the focused button: the headless window does not route its own key presses to the focused control.
                var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = back };
                back.RaiseEvent(escape);
                Dispatcher.UIThread.RunJobs();

                Assert.True(escape.Handled);
                Assert.True(page.IsAllUnits);
                Assert.False(view.IsSingleUnitLayout);
                Assert.Equal(selected, page.SelectedCheck?.Check.Id);
                Assert.False(Named<QualityControlDetailView>(view, "DetailArea").IsWide);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void A_click_on_a_mark_and_the_arrow_keys_pick_records_of_that_check()
    {
        var (db, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                var row = page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId);
                var strip = view.GetVisualDescendants().OfType<QcDayStrip>().Single(s => ReferenceEquals(s.DataContext, row));
                var yesterday = row.Cells.Single(c => c.Day == DateTime.Today.AddDays(-1));

                strip.Pick(yesterday.Column);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(checkId, page.SelectedCheck?.Check.Id);
                Assert.Equal(DateTime.Today.AddDays(-1), page.SelectedDay);
                Assert.Equal(yesterday.ToolTip, ToolTip.GetTip(strip));

                strip.Focus();
                Dispatcher.UIThread.RunJobs();
                window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(DateTime.Today.AddDays(-2), page.SelectedDay);
                Assert.True(page.History.Single(h => h.Record.Performed.Date == DateTime.Today.AddDays(-2)).IsHighlighted);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    /// <summary>Characterises the dialog checks of the QC page before they move to the shared helper: an open dialog is seen, and Escape from inside it is left to it.</summary>
    [AvaloniaFact]
    public void An_open_dialog_is_seen_and_keeps_Escape_for_itself()
    {
        var (db, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId).SelectCommand.Execute(null);
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                page.GridUnits.First(u => u.Unit.Unit.id == page.SelectedUnit?.Unit.id).OpenCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(page.IsSingleUnit);
                Assert.False(Named<DialogHost>(view, "DialogLayer").IsDialogOpen());

                page.Dialog.CreateDialog("QC", "A question").WithPrimaryButton("Yes", () => { }).Show();
                Dispatcher.UIThread.RunJobs();
                Assert.True(Named<DialogHost>(view, "DialogLayer").IsDialogOpen(), "the open dialog is seen");

                var inDialog = Named<DialogHost>(view, "DialogLayer").GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible);
                var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = inDialog };
                inDialog.RaiseEvent(escape);
                Dispatcher.UIThread.RunJobs();

                Assert.False(escape.Handled, "Escape from inside the dialog is the dialog's");
                Assert.True(page.IsSingleUnit);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    /// <summary>A25-08: with a dialog open, an Escape whose source is already outside the dialog (the dialog was detached while the key bubbled) still leaves the page where it is.</summary>
    [AvaloniaFact]
    public void Escape_with_a_dialog_open_does_not_leave_the_single_unit_view_even_from_outside_it()
    {
        var (db, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId).SelectCommand.Execute(null);
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                page.GridUnits.First(u => u.Unit.Unit.id == page.SelectedUnit?.Unit.id).OpenCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(page.IsSingleUnit);
                var back = Named<Button>(view, "AllUnitsButton");

                page.Dialog.CreateDialog("QC", "A question").WithPrimaryButton("Yes", () => { }).Show();
                Dispatcher.UIThread.RunJobs();
                Assert.True(Named<DialogHost>(view, "DialogLayer").IsDialogOpen(), "the open dialog is seen");

                var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = back };
                back.RaiseEvent(escape);
                Dispatcher.UIThread.RunJobs();

                Assert.False(escape.Handled, "the dialog owns Escape while it is open");
                Assert.True(page.IsSingleUnit);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }
}
