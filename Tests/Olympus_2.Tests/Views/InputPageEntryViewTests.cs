using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Lists;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;

namespace Olympus_2.Tests.Views;

public class InputPageEntryViewTests
{
    [AvaloniaFact]
    public void A_removed_choice_stays_stored_when_the_picker_is_drawn()
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page(), new Dictionary<string, string?> { ["@p.t.pick#1"] = "removed" });
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Equal("removed", vm.ToKeys()["@p.t.pick#1"]);
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "removed" && t.IsEffectivelyVisible);
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "not in list" && t.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_view_draws_fixed_and_open_tables_with_resolved_cell_styles()
    {
        var page = InputPageViewModelTests.Page();
        page.Tables.Add(new() { Id = "fixed", Rows = new() { Labels = new() { "First", "Second" } }, Columns = new() { new() { Id = "x" } } });
        var vm = new InputPageViewModel(page);
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var borders = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("PageTable")).ToList();
            Assert.Equal(2, borders.Count);
            Assert.All(borders, b => { Assert.NotNull(b.Background); Assert.True(b.Padding.Left > 0); });
            var reading = view.GetVisualDescendants().OfType<TextBox>().First(b => b.Classes.Contains("PageCell"));
            Assert.True(view.TryFindResource("PageCellMinWidth", out var width));
            Assert.Equal((double)width!, reading.MinWidth);
            Assert.Equal(Avalonia.Media.TextAlignment.Center, reading.TextAlignment);
            var calculated = view.GetVisualDescendants().OfType<TextBlock>().First(b => b.Classes.Contains("PageCalculated"));
            Assert.False(calculated.Focusable);
            vm.Tables[0].PasteText("12\tB\tSample\n13\tA\tOther", 1, 1);
            Assert.Equal("13", vm.ToKeys()["@p.t.r#2"]);
        }
        finally { window.Close(); }
    }
    /// <summary>The header and every row are one grid: whatever the row label's width, each cell sits under its column title.</summary>
    [AvaloniaFact]
    public void Cells_line_up_under_their_column_titles_whatever_the_row_label_width()
    {
        var page = new Olympus_2.Models.Testing.Suites.SuitePage { Id = "p", Tables = { new() { Id = "t", RowLabel = "Exam",
            Rows = new() { Labels = new() { "A", "Lumbar Spine (A/P) and a long label" } },
            Columns = { new() { Id = "x", Label = "Measurement Uncertainty", Unit = "kV" }, new() { Id = "pick", Label = "Filter", Kind = "choice", Items = new() { "Al", "Cu" } },
                new() { Id = "y", Label = "SDD", Unit = "in", Kind = "calculated", Formula = "{x} - 12" } } } } };
        var vm = new InputPageViewModel(page);
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            double Left(Control c) => Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(0, 0), view)!.Value.X;
            var headers = view.GetVisualDescendants().OfType<StackPanel>().Where(p => p.DataContext is Olympus_2.Models.Testing.Suites.PageColumn).ToList();
            Assert.Equal(3, headers.Count);
            foreach (var row in vm.Tables[0].Rows)
                for (var c = 0; c < 3; c++)
                {
                    var cell = view.GetVisualDescendants().OfType<StackPanel>().First(p => ReferenceEquals(p.DataContext, row.Cells[c]));
                    Assert.Equal(Left(headers[c]), Left(cell), 1);
                    Assert.Equal(headers[c].Bounds.Width, cell.Bounds.Width, 1);
                }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_column_is_wide_enough_for_its_longest_title_word()
    {
        Assert.Equal(InputPageEntryView.PageColumnWidth("kVp"), InputPageEntryView.PageColumnWidth("SDD"));
        Assert.True(InputPageEntryView.PageColumnWidth("Measurement Uncertainty") > InputPageEntryView.PageColumnWidth("kVp"));
        Assert.Equal(Math.Max(InputPageEntryView.PageColumnWidth("Measurement"), InputPageEntryView.PageColumnWidth("Uncertainty")), InputPageEntryView.PageColumnWidth("Measurement Uncertainty"));
    }

    [AvaloniaFact]
    public void A_number_sits_in_the_middle_of_its_cell_and_row_labels_are_centred()
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page());
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var cell = vm.Tables[0].Rows[0].Cells[0];
            cell.Text = "60";
            Dispatcher.UIThread.RunJobs();
            var box = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Classes.Contains("PageCell") && ReferenceEquals(t.DataContext, cell));
            var text = box.GetVisualDescendants().OfType<TextPresenter>().Single();
            var middle = text.TranslatePoint(new Avalonia.Point(text.Bounds.Width / 2, 0), box)!.Value.X;
            Assert.True(Math.Abs(middle - box.Bounds.Width / 2) < 2, $"text centre {middle}, box width {box.Bounds.Width}");
            Assert.All(view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("PageRowLabel")),
                t => Assert.Equal(Avalonia.Media.TextAlignment.Center, t.TextAlignment));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Keyboard_focus_skips_calculated_cells_and_moves_down_and_to_the_new_row()
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page());
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var first = vm.Tables[0].Rows[0].Cells[0];
            view.FocusCell(first);
            Key(view, first, Avalonia.Input.Key.Tab);
            Assert.Same(vm.Tables[0].Rows[0].Cells[2], ((Control)window.FocusManager!.GetFocusedElement()!).DataContext);
            Key(view, vm.Tables[0].Rows[0].Cells[2], Avalonia.Input.Key.Enter);
            Assert.Same(vm.Tables[0].Rows[1].Cells[2], ((Control)window.FocusManager!.GetFocusedElement()!).DataContext);
            Key(view, vm.Tables[0].Rows[1].Cells[2], Avalonia.Input.Key.Enter, KeyModifiers.Control);
            Assert.Same(vm.Tables[0].Rows[0].Cells[2], ((Control)window.FocusManager!.GetFocusedElement()!).DataContext);
            var picker = view.GetVisualDescendants().OfType<ComboBox>().First(c => ReferenceEquals(c.DataContext, vm.Tables[0].Rows[0].Cells[2]));
            picker.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "b" });
            Assert.Equal("B", vm.ToKeys()["@p.t.pick#1"]);
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public void Ctrl_D_fills_the_cell_from_above_and_moves_down()
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page());
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            vm.Tables[0].PasteText("10\n20", 1, 1);
            Dispatcher.UIThread.RunJobs();
            var third = vm.Tables[0].Rows[2].Cells[0];
            view.FocusCell(third);
            Key(view, third, Avalonia.Input.Key.D, KeyModifiers.Control);
            Assert.Equal("30", vm.Tables[0].Stored(3, vm.Tables[0].Columns[0].Id));
            Assert.Contains(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("FillHandle"));
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public void A_dragged_block_shows_the_statistics_copies_and_fills_down()
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page());
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            vm.Tables[0].PasteText("10\n20\n30", 1, 1);
            Dispatcher.UIThread.RunJobs();
            var stats = view.GetVisualDescendants().OfType<ListStatsBar>().First(b => b.Name == "BlockStats");
            Assert.False(stats.IsVisible);
            view.SelectBlockForTest(vm.Tables[0], new CellBlock(0, 0, 2, 0));
            Assert.True(stats.IsVisible);
            Assert.Contains(stats.Figures, s => s.Label == "Mean" && s.Text == "20");
            Assert.Equal(3, view.GetVisualDescendants().OfType<TextBox>().Count(t => t.Classes.Contains("BlockSelected")));
            Key(view, vm.Tables[0].Rows[0].Cells[0], Avalonia.Input.Key.Escape);
            Assert.Null(view.Block);
            Assert.False(stats.IsVisible);

            view.SelectBlockForTest(vm.Tables[0], new CellBlock(3, 0, 4, 0));
            Key(view, vm.Tables[0].Rows[3].Cells[0], Avalonia.Input.Key.D, KeyModifiers.Control);
            Assert.Equal("40", vm.Tables[0].Stored(4, vm.Tables[0].Columns[0].Id));
            vm.Undo();
            Assert.Null(vm.Tables[0].Stored(4, vm.Tables[0].Columns[0].Id));
        }
        finally { window.Close(); }
    }
    private static void Key(InputPageEntryView view, PageCellViewModel cell, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var field = view.GetVisualDescendants().OfType<Control>().First(c => c is TextBox or ComboBox && ReferenceEquals(c.DataContext, cell) && c.IsEffectivelyVisible);
        field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
        Dispatcher.UIThread.RunJobs();
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failing_paste_is_reported_in_the_page_message_and_does_not_escape(bool failsLate)
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page());
        var view = new InputPageEntryView
        {
            DataContext = vm,
            ClipboardTextReader = async () =>
            {
                if (failsLate) await Task.Yield();
                throw new InvalidOperationException("clipboard is locked by another process");
            }
        };
        var window = new Window { Width = 1000, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var cell = vm.Tables[0].Rows[0].Cells[0];
            view.FocusCell(cell);
            var field = view.GetVisualDescendants().OfType<Control>().First(c => c is TextBox or ComboBox && ReferenceEquals(c.DataContext, cell) && c.IsEffectivelyVisible);
            var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Avalonia.Input.Key.V, KeyModifiers = KeyModifiers.Control };
            field.RaiseEvent(args);
            Assert.True(args.Handled);
            await view.LastPaste;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Could not paste from the clipboard.", vm.Toast);
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public void Read_only_cells_take_no_focus_or_input()
    {
        var vm = new InputPageViewModel(InputPageViewModelTests.Page(), isReadOnly: true);
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.All(view.GetVisualDescendants().OfType<TextBox>(), b => { Assert.True(b.IsReadOnly); Assert.False(b.Focusable); });
            Assert.All(view.GetVisualDescendants().OfType<ComboBox>(), b => Assert.False(b.IsEnabled));
            vm.Cells[0].Text = "9"; Assert.Empty(vm.ToKeys());
        }
        finally { window.Close(); }
    }
}
