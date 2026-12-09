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
///     The QC page's floor plan laid out at a laptop and a desktop size: the band, the overview and the rooms fit the
///     window, a room opens its unit in the details bar under its row (the day grid over four weeks, then the wide
///     detail with the page's one Primary button), and Escape or Close folds the bar unless a dialog has the key.
/// </summary>
public class QcPageLayoutTests
{
    private static (TestDatabase Db, int UnitId, int CheckId) Setup()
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
        return (db, unit.id!.Value, check);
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

    private static QcRoomTile Tile(QualityControlViewModel page, int unitId) =>
        page.FloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles).Single(t => t.UnitId == unitId);

    private static void Open(QualityControlViewModel page, int unitId)
    {
        Tile(page, unitId).OpenCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void AssertFits(QualityControlView view, Window window, params string[] parts)
    {
        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0);
        Assert.True(view.Bounds.Width <= window.Width + 0.5, $"the page is {view.Bounds.Width} wide in a {window.Width} window");
        Assert.True(view.Bounds.Height <= window.Height + 0.5, $"the page is {view.Bounds.Height} high in a {window.Height} window");
        foreach (var name in parts)
        {
            var part = Named<Control>(view, name);
            Assert.True(part.Bounds.Width > 0 && part.Bounds.Height > 0, $"{name} has no room");
            var right = part.TranslatePoint(new Point(part.Bounds.Width, 0), view)!.Value.X;
            Assert.True(right <= view.Bounds.Width + 0.5, $"{name} ends at {right}, past the page's {view.Bounds.Width}");
        }
    }

    private static List<Button> VisiblePrimaries(Control view) =>
        view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("Primary") && b.IsEffectivelyVisible).ToList();

    [AvaloniaTheory]
    [InlineData(1366, 768)]
    [InlineData(1920, 1080)]
    public void The_floor_plan_fits_the_window_and_a_room_opens_its_unit_under_its_row(double width, double height)
    {
        var (db, unitId, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page, width, height);
            try
            {
                Assert.False(Named<Panel>(view, "LensArea").IsVisible, "one site opens straight away");
                AssertFits(view, window, "Band", "OverviewPanel", "PlanScroll");
                Assert.True(page.TileColumns >= 2, $"{page.TileColumns} tiles per row at {width}");
                // The QC page's floor plan is virtualised (QC-09): six rooms, the rows in view built.
                Assert.Equal(6, page.FloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles).Count());
                var tiles = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("RoomTile")).ToList();
                Assert.InRange(tiles.Count, 1, 6);
                Assert.Empty(view.GetVisualDescendants().OfType<QcUnitDetailBar>());

                Open(page, unitId);
                Assert.True(view.IsSingleUnitLayout);
                var bar = Assert.Single(view.GetVisualDescendants().OfType<QcUnitDetailBar>());
                Assert.Equal(QcDayGrid.FourWeeks, Named<QcDayHeader>(bar, "DayHeader").Days!.Count);
                var grid = Named<QualityControlGridView>(bar, "GridArea");
                var detail = Named<QualityControlDetailView>(bar, "DetailArea");
                Assert.True(detail.IsWide);
                Assert.True(detail.TranslatePoint(new Point(0, 0), view)!.Value.Y >= grid.TranslatePoint(new Point(0, grid.Bounds.Height), view)!.Value.Y - 0.5,
                    "the wide detail sits under the grid");
                var tile = view.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("RoomTile") && (b.DataContext as QcRoomTile)?.UnitId == unitId);
                Assert.True(bar.TranslatePoint(new Point(0, 0), view)!.Value.Y >= tile.TranslatePoint(new Point(0, tile.Bounds.Height), view)!.Value.Y - 0.5,
                    "the bar sits under the room's row");
                var right = bar.TranslatePoint(new Point(bar.Bounds.Width, 0), view)!.Value.X;
                Assert.True(right <= view.Bounds.Width + 0.5, $"the bar ends at {right}, past the page's {view.Bounds.Width}");

                page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId).SelectCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                var primary = Assert.Single(VisiblePrimaries(view));
                Assert.Equal("RecordButton", primary.Name);
                Assert.True(Named<QcTrendChart>(view, "TrendChart").Bounds.Height > 0);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Escape_closes_the_details_bar_and_its_close_button_has_the_focus()
    {
        var (db, unitId, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                Open(page, unitId);
                page.GridUnits.SelectMany(u => u.Rows).Single(r => r.CheckId == checkId).SelectCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(page.IsSingleUnit);
                var close = Named<Button>(view, "CloseUnitButton");
                Assert.True(close.IsEffectivelyVisible);
                Assert.Same(page.ShowAllUnitsCommand, close.Command);
                Assert.True(close.IsFocused, "the bar's Close takes the focus when the bar opens");
                Assert.False(Named<DialogHost>(view, "DialogLayer").IsDialogOpen(), "no dialog is open");

                // Raised on the focused button: the headless window does not route its own key presses to the focused control.
                var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = close };
                close.RaiseEvent(escape);
                Dispatcher.UIThread.RunJobs();

                Assert.True(escape.Handled);
                Assert.True(page.IsAllUnits);
                Assert.False(view.IsSingleUnitLayout);
                Assert.Empty(view.GetVisualDescendants().OfType<QcUnitDetailBar>());
                Assert.Equal(checkId, page.SelectedCheck?.Check.Id);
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
        var (db, unitId, checkId) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                Open(page, unitId);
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

    /// <summary>An open dialog is seen, and Escape from inside it is left to it.</summary>
    [AvaloniaFact]
    public void An_open_dialog_is_seen_and_keeps_Escape_for_itself()
    {
        var (db, unitId, _) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                Open(page, unitId);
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

    /// <summary>A25-08: with a dialog open, an Escape whose source is already outside the dialog still leaves the bar open.</summary>
    [AvaloniaFact]
    public void Escape_with_a_dialog_open_does_not_close_the_details_bar_even_from_outside_it()
    {
        var (db, unitId, _) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                Open(page, unitId);
                Assert.True(page.IsSingleUnit);
                var close = Named<Button>(view, "CloseUnitButton");

                page.Dialog.CreateDialog("QC", "A question").WithPrimaryButton("Yes", () => { }).Show();
                Dispatcher.UIThread.RunJobs();
                Assert.True(Named<DialogHost>(view, "DialogLayer").IsDialogOpen(), "the open dialog is seen");

                var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = close };
                close.RaiseEvent(escape);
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

    [AvaloniaFact]
    public void The_overview_tabs_switch_and_a_past_day_shows_the_back_to_today_bar()
    {
        var (db, _, _) = Setup();
        using (db)
        {
            var page = new QualityControlViewModel();
            var (view, window) = Show(page, 1920, 1080);
            try
            {
                Assert.True(Named<Control>(view, "HealthArea").IsEffectivelyVisible);
                Assert.NotEmpty(view.GetVisualDescendants().OfType<QcRing>());

                Named<TabItem>(view, "WeekTab").IsSelected = true;   // QC-07: the overview's tabs are a TabControl
                Dispatcher.UIThread.RunJobs();
                Assert.True(Named<Control>(view, "WeekArea").IsEffectivelyVisible);
                // A TabControl takes the unselected tab's content out of the tree.
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.Name == "HealthArea" && c.IsEffectivelyVisible);
                Assert.Equal(7, Named<Control>(view, "WeekArea").GetVisualDescendants().OfType<QcDayBar>().Count());

                Assert.False(Named<Border>(view, "PastDayBar").IsVisible);
                page.WeekDays.Concat(page.MonthDays).First(d => d.Day == DateTime.Today.AddDays(-1)).PickCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(Named<Border>(view, "PastDayBar").IsEffectivelyVisible);
                Named<Button>(view, "BackToTodayButton").Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.False(Named<Border>(view, "PastDayBar").IsVisible);

                Named<Button>(view, "FamiliesButton").Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(Named<Border>(view, "FamiliesPanel").IsEffectivelyVisible);
                Assert.False(Named<RoomFloorPlan>(view, "FloorPlan").IsVisible);
            }
            finally
            {
                window.Close();
                GlobalConfig.currentUser = null;
            }
        }
    }
}
