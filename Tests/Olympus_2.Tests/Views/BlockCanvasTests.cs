using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Olympus_2.ViewModels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The report designer's block canvas (Controls/BlockCanvas): cards, selection, keyboard edits, drops and page-break markers.</summary>
public class BlockCanvasTests
{
    /// <summary>A plain layout host: applies every accepted edit and raises PropertyChanged like the template draft does.</summary>
    private sealed class FakeHost : ILayoutHost
    {
        private ReportLayout _layout;
        private string? _selected;

        public FakeHost(ReportLayout layout, bool canEdit = true)
        {
            _layout = layout;
            CanEdit = canEdit;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ReportLayout Layout => _layout;

        public string? SelectedBlockId
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedBlockId)));
            }
        }

        public bool CanEdit { get; }

        public IReadOnlyList<TestChoice> TestChoices { get; } = new List<TestChoice>();

        public IReadOnlyList<string> SectionChoices { get; } = new List<string>();

        public bool Apply(LayoutEdit edit)
        {
            if (!edit.Ok) return false;
            _layout = edit.Layout;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Layout)));
            return true;
        }
    }

    private static ReportBlock B(string type, string id, params List<ReportBlock>[] columns) =>
        new() { Type = type, Id = id, Children = columns.Length > 0 ? columns.ToList() : null };

    /// <summary>Header h1; body b1 text, b2 columns ([b3, b4] and an empty column), b5 summary table (internal, with a condition), b6 page break, b7 text; footer f1.</summary>
    private static ReportLayout Layout()
    {
        var intro = B("text", "b1");
        intro.Props["text"] = "Introduction";
        var table = B("summaryTable", "b5");
        table.Tags.Add("internal");
        table.When = "failed_count > 0";
        return new ReportLayout
        {
            Header = { B("text", "h1") },
            Body =
            {
                intro,
                B("columns", "b2", new List<ReportBlock> { B("text", "b3"), B("text", "b4") }, new List<ReportBlock>()),
                table,
                B("pageBreak", "b6"),
                B("text", "b7"),
            },
            Footer = { B("text", "f1") },
        };
    }

    private static (Window Window, BlockCanvas Canvas, FakeHost Host) Show(bool canEdit = true)
    {
        var host = new FakeHost(Layout(), canEdit);
        var canvas = new BlockCanvas { Host = host };
        var window = new Window { Width = 1200, Height = 1000, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, canvas, host);
    }

    private static string BodyIds(FakeHost host) => string.Join(",", host.Layout.Body.Select(b => b.Id));

    private static Border Card(BlockCanvas canvas, string id) =>
        canvas.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("BlockCard") && Equals(b.Tag, id));

    private static Border Column(BlockCanvas canvas, string tag) =>
        canvas.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("BlockColumn") && Equals(b.Tag, tag));

    /// <summary>A point inside a control (fractions of its width and height), in the canvas's coordinates.</summary>
    private static Point At(BlockCanvas canvas, Control control, double fx = 0.5, double fy = 0.5) =>
        control.TranslatePoint(new Point(control.Bounds.Width * fx, control.Bounds.Height * fy), canvas)!.Value;

    private static IEnumerable<TextBlock> Texts(BlockCanvas canvas, string text) =>
        canvas.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == text && t.IsEffectivelyVisible);

    private static void Press(BlockCanvas canvas, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
        Dispatcher.UIThread.RunJobs();
        canvas.UpdateLayout();
    }

    private static PageMap Map(ReportLayout layout) =>
        PageMap.From(new[] { "@@b1@@ @@b2@@", "@@b5@@", "rows of the summary table", "@@b7@@" }, layout);

    [AvaloniaFact]
    public void The_canvas_renders_with_a_size_and_draws_its_cards()
    {
        var (window, canvas, _) = Show();

        Assert.True(canvas.Bounds.Width > 0 && canvas.Bounds.Height > 0, $"canvas bounds {canvas.Bounds}");
        Assert.True(Card(canvas, "b1").Bounds.Height > 0);
        Assert.NotNull(window.CaptureRenderedFrame());
        foreach (var label in new[] { "Header", "Body", "Footer" }) Assert.NotEmpty(Texts(canvas, label));
        window.Close();
    }

    [AvaloniaFact]
    public void A_card_is_drawn_for_every_block_in_reading_order()
    {
        var (window, canvas, _) = Show();

        Assert.Equal(new[] { "h1", "b1", "b2", "b3", "b4", "b5", "b6", "b7", "f1" }, canvas.CardIds);
        window.Close();
    }

    [AvaloniaFact]
    public void A_card_shows_the_block_summary_and_its_Internal_and_When_chips()
    {
        var (window, canvas, host) = Show();
        var facts = new SampleFacts(TestCount: 12, FailedCount: 1);
        canvas.Facts = facts;
        Dispatcher.UIThread.RunJobs();

        var expected = BlockSummaries.Summarize(host.Layout.Body[2], facts);
        Assert.NotEmpty(Texts(canvas, expected));
        Assert.NotEmpty(Texts(canvas, BlockSummaries.Summarize(host.Layout.Body[0], facts)));
        Assert.Single(Texts(canvas, "Internal"));
        Assert.Single(Texts(canvas, "When"));
        Assert.NotEmpty(Texts(canvas, "Drop blocks here"));   // the empty column of b2
        window.Close();
    }

    [AvaloniaFact]
    public void Clicking_a_card_selects_it_and_clicking_empty_canvas_clears_the_selection()
    {
        var (window, canvas, host) = Show();
        var card = Card(canvas, "b5");
        var point = card.TranslatePoint(new Point(card.Bounds.Width / 2, card.Bounds.Height / 2), window)!.Value;

        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("b5", host.SelectedBlockId);

        var empty = canvas.TranslatePoint(new Point(4, 4), window)!.Value;
        window.MouseDown(empty, MouseButton.Left);
        window.MouseUp(empty, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(host.SelectedBlockId);
        window.Close();
    }

    [AvaloniaFact]
    public void Delete_removes_the_selected_block()
    {
        var (window, canvas, host) = Show();
        host.SelectedBlockId = "b5";

        Press(canvas, Key.Delete);

        Assert.Equal("b1,b2,b6,b7", BodyIds(host));
        Assert.DoesNotContain("b5", canvas.CardIds);
        window.Close();
    }

    [AvaloniaFact]
    public void Alt_Down_moves_the_selected_block_one_place_down_and_Alt_Up_moves_it_back()
    {
        var (window, canvas, host) = Show();
        host.SelectedBlockId = "b1";

        Press(canvas, Key.Down, KeyModifiers.Alt);
        Assert.Equal("b2,b1,b5,b6,b7", BodyIds(host));
        Assert.Equal("b1", host.SelectedBlockId);

        Press(canvas, Key.Up, KeyModifiers.Alt);
        Assert.Equal("b1,b2,b5,b6,b7", BodyIds(host));
        window.Close();
    }

    [AvaloniaFact]
    public void Ctrl_D_duplicates_the_selected_block_right_after_it_and_selects_the_copy()
    {
        var (window, canvas, host) = Show();
        host.SelectedBlockId = "b1";

        Press(canvas, Key.D, KeyModifiers.Control);

        Assert.Equal("b1,b8,b2,b5,b6,b7", BodyIds(host));
        Assert.Equal("b8", host.SelectedBlockId);
        Assert.Contains("b8", canvas.CardIds);
        window.Close();
    }

    [AvaloniaFact]
    public void Up_and_Down_move_the_selection_through_the_cards_in_reading_order()
    {
        var (window, canvas, host) = Show();
        host.SelectedBlockId = "b1";

        Press(canvas, Key.Down);
        Assert.Equal("b2", host.SelectedBlockId);
        Press(canvas, Key.Down);
        Assert.Equal("b3", host.SelectedBlockId);
        Press(canvas, Key.Up);
        Assert.Equal("b2", host.SelectedBlockId);
        Assert.Equal("b1,b2,b5,b6,b7", BodyIds(host));
        window.Close();
    }

    [AvaloniaFact]
    public void A_read_only_host_ignores_the_editing_keys_and_drops()
    {
        var (window, canvas, host) = Show(canEdit: false);
        var before = host.Layout;
        host.SelectedBlockId = "b1";

        Press(canvas, Key.Delete);
        Press(canvas, Key.Down, KeyModifiers.Alt);
        Press(canvas, Key.D, KeyModifiers.Control);
        var dropped = canvas.Drop(new BlockDragItem(null, "b1"), At(canvas, Card(canvas, "b7"), fy: 0.9));

        Assert.False(dropped);
        Assert.Same(before, host.Layout);
        Assert.Equal("b1,b2,b5,b6,b7", BodyIds(host));
        window.Close();
    }

    [AvaloniaFact]
    public void Dropping_a_card_on_the_lower_half_of_another_moves_it_after_that_card()
    {
        var (window, canvas, host) = Show();

        var moved = canvas.Drop(new BlockDragItem(null, "b1"), At(canvas, Card(canvas, "b5"), fy: 0.9));

        Assert.True(moved);
        Assert.Equal("b2,b5,b1,b6,b7", BodyIds(host));
        Assert.Equal("b1", host.SelectedBlockId);
        window.Close();
    }

    [AvaloniaFact]
    public void Dropping_a_palette_entry_inserts_a_new_block_of_that_type()
    {
        var (window, canvas, host) = Show();

        var inserted = canvas.Drop(new BlockDragItem("heading", null), At(canvas, Card(canvas, "b7"), fy: 0.9));

        Assert.True(inserted);
        Assert.Equal(6, host.Layout.Body.Count);
        Assert.Equal("heading", host.Layout.Body[5].Type);
        Assert.Equal(host.Layout.Body[5].Id, host.SelectedBlockId);
        Assert.Contains(host.Layout.Body[5].Id, canvas.CardIds);
        window.Close();
    }

    [AvaloniaFact]
    public void DropTargetAt_gives_a_column_target_over_an_empty_column_and_a_dropped_card_lands_there()
    {
        var (window, canvas, host) = Show();

        var point = At(canvas, Column(canvas, "b2#1"));
        Assert.Equal(new BlockTarget(BlockTarget.Body, "b2", 1, 0), canvas.DropTargetAt(point));
        Assert.Equal(new BlockTarget(BlockTarget.Body, "b2", 0, 0), canvas.DropTargetAt(At(canvas, Card(canvas, "b3"), fy: 0.1)));
        Assert.Equal(new BlockTarget(BlockTarget.Body, null, 0, 3), canvas.DropTargetAt(At(canvas, Card(canvas, "b5"), fy: 0.9)));

        Assert.True(canvas.Drop(new BlockDragItem(null, "b7"), point));
        Assert.Equal("b7", host.Layout.Body[1].Children![1].Single().Id);
        window.Close();
    }

    [AvaloniaFact]
    public void A_refused_drop_changes_nothing_and_raises_EditRefused()
    {
        var (window, canvas, host) = Show();
        string? problem = null;
        canvas.EditRefused += p => problem = p;
        var before = host.Layout;

        var dropped = canvas.Drop(new BlockDragItem(null, "b6"), At(canvas, Card(canvas, "h1"), fy: 0.9));   // a page break into the header

        Assert.False(dropped);
        Assert.Same(before, host.Layout);
        Assert.False(string.IsNullOrWhiteSpace(problem));
        window.Close();
    }

    private static IEnumerable<Border> Sheets(BlockCanvas canvas) =>
        canvas.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("Sheet"));

    [AvaloniaFact]
    public void The_body_is_drawn_as_one_labelled_sheet_per_page_with_the_header_and_footer_on_every_sheet()
    {
        var (window, canvas, _) = Show();

        var sheets = Sheets(canvas).ToList();
        Assert.Equal(2, sheets.Count);
        Assert.Single(Texts(canvas, "Page 1"));
        Assert.Single(Texts(canvas, "Page 2"));
        Assert.NotEmpty(Texts(canvas, "Header"));
        Assert.Contains(sheets[0].GetVisualDescendants().OfType<Border>(), b => Equals(b.Tag, "b1"));
        Assert.Contains(sheets[1].GetVisualDescendants().OfType<Border>(), b => Equals(b.Tag, "b7"));
        Assert.Single(Texts(canvas, "Header (repeats on every page)"));    // the read-only copy on sheet 2
        Assert.Single(Texts(canvas, "Footer (repeats on every page)"));    // the read-only copy on sheet 1; the editable footer is on the last sheet
        Assert.Equal(new[] { "h1", "b1", "b2", "b3", "b4", "b5", "b6", "b7", "f1" }, canvas.CardIds);
        window.Close();
    }

    [AvaloniaFact]
    public void The_Add_Page_button_adds_a_page_break_and_one_more_sheet()
    {
        var (window, canvas, host) = Show();
        var button = canvas.GetVisualDescendants().OfType<Button>().Single(b => b.GetType() == typeof(Button));

        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        canvas.UpdateLayout();

        Assert.Equal("b1,b2,b5,b6,b7,b8", BodyIds(host));
        Assert.Equal("b8", host.SelectedBlockId);
        Assert.Equal(3, Sheets(canvas).Count());
        Assert.Single(Texts(canvas, "Page 3"));
        window.Close();
    }

    [AvaloniaFact]
    public void A_read_only_canvas_has_no_Add_Page_button_and_AddPage_does_nothing()
    {
        var (window, canvas, host) = Show(canEdit: false);

        Assert.DoesNotContain(canvas.GetVisualDescendants().OfType<Button>(), b => b.GetType() == typeof(Button));
        Assert.False(canvas.AddPage());
        Assert.Equal("b1,b2,b5,b6,b7", BodyIds(host));
        window.Close();
    }

    [AvaloniaFact]
    public void A_block_can_be_dropped_on_another_sheet_and_below_a_sheets_page_break_means_before_it()
    {
        var (window, canvas, host) = Show();

        Assert.True(canvas.Drop(new BlockDragItem(null, "b1"), At(canvas, Card(canvas, "b7"), fy: 0.9)));   // end of sheet 2
        Assert.Equal("b2,b5,b6,b7,b1", BodyIds(host));
        Dispatcher.UIThread.RunJobs();
        canvas.UpdateLayout();

        var target = canvas.DropTargetAt(At(canvas, Card(canvas, "b6"), fy: 0.95));   // below sheet 1's page break
        Assert.Equal(new BlockTarget("body", null, 0, 2), target);                    // before the break (b2, b5 | b6)
        window.Close();
    }

    [AvaloniaFact]
    public void The_sheets_follow_the_zoom_and_hit_testing_follows_it()
    {
        var (window, canvas, host) = Show();   // a 1200 wide window

        Assert.Equal(1.0, canvas.SheetScale);   // a wide canvas no longer blows the sheets up: 100 % is the base width
        canvas.Zoom = 150;
        Dispatcher.UIThread.RunJobs();
        canvas.UpdateLayout();

        Assert.Equal(1.5, canvas.SheetScale);
        var sheet = Sheets(canvas).First();
        var width = sheet.TranslatePoint(new Point(sheet.Bounds.Width, 0), canvas)!.Value.X - sheet.TranslatePoint(default, canvas)!.Value.X;
        Assert.True(width > 1000, $"sheet width {width}");

        var target = canvas.DropTargetAt(At(canvas, Card(canvas, "b7"), fy: 0.9));
        Assert.Equal(new BlockTarget("body", null, 0, 5), target);

        Assert.True(canvas.Drop(new BlockDragItem(null, "b7"), At(canvas, Card(canvas, "b1"), fy: 0.1)));
        Assert.Equal("b7,b1,b2,b5,b6", BodyIds(host));
        window.Close();
    }

    [AvaloniaFact]
    public void Ctrl_and_the_wheel_zoom_one_step_inside_the_range_and_the_plain_wheel_does_not()
    {
        var (window, canvas, _) = Show();

        Assert.False(canvas.ZoomByWheel(-1, KeyModifiers.None));
        Assert.False(canvas.ZoomByWheel(0, KeyModifiers.Control));
        Assert.Equal(SheetZoom.Default, canvas.Zoom);

        Assert.True(canvas.ZoomByWheel(-1, KeyModifiers.Control));
        Assert.Equal(75, canvas.Zoom);
        Assert.Equal(0.75, canvas.SheetScale);
        Assert.True(canvas.ZoomByWheel(1, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal(100, canvas.Zoom);

        for (var i = 0; i < 12; i++) canvas.ZoomByWheel(-1, KeyModifiers.Control);
        Assert.Equal(SheetZoom.Min, canvas.Zoom);
        for (var i = 0; i < 12; i++) canvas.ZoomByWheel(1, KeyModifiers.Control);
        Assert.Equal(SheetZoom.Max, canvas.Zoom);

        canvas.Zoom = 5000;   // a value from outside is held to the range too
        Assert.Equal(SheetZoom.Max, canvas.Zoom);
        Assert.Equal(SheetZoom.Max / 100, canvas.SheetScale);
        window.Close();
    }

    [Fact]
    public void The_zoom_steps_stay_inside_their_range()
    {
        Assert.Equal(125, SheetZoom.In(100));
        Assert.Equal(75, SheetZoom.Out(100));
        Assert.Equal(SheetZoom.Max, SheetZoom.In(SheetZoom.Max));
        Assert.Equal(SheetZoom.Min, SheetZoom.Out(SheetZoom.Min));
        Assert.Equal(SheetZoom.Default, SheetZoom.Clamp(double.NaN));
    }

    [AvaloniaFact]
    public void A_narrow_canvas_keeps_the_sheets_at_their_base_scale()
    {
        var host = new FakeHost(Layout());
        var canvas = new BlockCanvas { Host = host };
        var window = new Window { Width = 500, Height = 900, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Equal(1.0, canvas.SheetScale);
        window.Close();
    }

    [AvaloniaFact]
    public void Page_ends_in_the_PDF_are_drawn_as_dashed_labelled_lines_after_the_block_and_grey_when_stale()
    {
        var (window, canvas, host) = Show();

        canvas.PageMap = Map(host.Layout);   // b1 b2 on PDF page 1, b5 on page 2, b7 on page 4 (after the page break)
        Dispatcher.UIThread.RunJobs();
        canvas.UpdateLayout();

        var one = Assert.Single(Texts(canvas, "Page 1 ends here in the PDF"));
        var two = Assert.Single(Texts(canvas, "Page 2 ends here in the PDF"));
        Assert.Equal(1.0, one.Parent is Control p1 ? p1.Opacity : 1.0);
        Assert.Empty(Texts(canvas, "Page 3 ends here in the PDF"));   // that page ends at the page break on purpose
        Assert.True(Card(canvas, "b2").Bounds.Bottom <= ((Control)one.Parent!).Bounds.Top + 0.5);
        Assert.True(((Control)two.Parent!).Bounds.Top >= Card(canvas, "b5").Bounds.Bottom - 0.5);

        canvas.MarkersStale = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(((Control)Assert.Single(Texts(canvas, "Page 1 ends here in the PDF")).Parent!).Opacity < 1);

        canvas.PageMap = PageMap.From(new[] { "@@zz@@", "more" }, new ReportLayout { Body = { B("text", "zz") } });
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(canvas.GetVisualDescendants().OfType<Control>(), c => c.Classes.Contains("PdfPageEnd"));
        Assert.Equal(9, canvas.CardIds.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void Replacing_the_host_draws_the_new_layout_and_stops_following_the_old_host()
    {
        var (window, canvas, oldHost) = Show();
        var second = new ReportLayout { Body = { B("text", "b1") } };
        var newHost = new FakeHost(second);

        canvas.Host = newHost;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { "b1" }, canvas.CardIds);

        oldHost.Apply(LayoutEditor.Remove(oldHost.Layout, "b7"));
        oldHost.SelectedBlockId = "b5";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { "b1" }, canvas.CardIds);
        window.Close();
    }
}
