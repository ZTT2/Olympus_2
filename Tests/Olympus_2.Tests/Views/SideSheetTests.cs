using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.ViewModels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The side sheet (Controls/SideSheet.cs, standards S4): open and close, keys, the unsaved-changes question, the ⋯ menu.</summary>
public class SideSheetTests
{
    /// <summary>A page with a list column and a side sheet holding one text box, in a plain window.</summary>
    private sealed class Fixture : IDisposable
    {
        public int Saved;
        public int Cancelled;
        public readonly TextBox Box = new();
        public readonly TextBox PageBox = new();
        public readonly SideSheet Sheet;
        public readonly Window Window;

        public Fixture(bool open = true)
        {
            Sheet = new SideSheet
            {
                Title = "Edit Test Equipment",
                PrimaryText = "Save Changes",
                PrimaryCommand = new RelayCommand(() => Saved++),
                CancelCommand = new RelayCommand(() => Cancelled++),
                Content = new StackPanel { Children = { Box, new ComboBox { ItemsSource = new[] { "Daily", "Weekly" } } } },
                IsOpen = open
            };
            Grid.SetColumn(Sheet, 1);
            var page = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { PageBox, Sheet } };
            Sheet.Width = 400;
            Window = new Window { Width = 1200, Height = 800, Content = page };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Part<T>(string name) where T : Control =>
            Sheet.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public void Press(Control focus, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            focus.Focus();
            Dispatcher.UIThread.RunJobs();
            Window.KeyPressQwerty(key, modifiers);
            Window.KeyReleaseQwerty(key, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose() => Window.Close();
    }

    [AvaloniaFact]
    public void A_closed_sheet_takes_no_room_and_opening_it_pushes_the_page_aside_and_focuses_its_first_box()
    {
        using var f = new Fixture(open: false);
        Assert.False(f.Sheet.IsVisible);
        var fullWidth = f.PageBox.Bounds.Width;

        f.Sheet.IsOpen = true;
        Dispatcher.UIThread.RunJobs();
        f.Window.UpdateLayout();

        Assert.True(f.Sheet.IsVisible);
        Assert.True(f.PageBox.Bounds.Width < fullWidth - 300, "the page column should give the sheet its room");
        Assert.True(f.Box.IsFocused);
    }

    [AvaloniaFact]
    public void The_footer_keeps_the_order_status_cancel_secondary_primary_and_names_the_keys()
    {
        using var f = new Fixture();
        f.Sheet.Secondary = new Button { Name = "Extra", Content = "Record Reading" };
        f.Sheet.Message = "Required: Name";
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, Grid.GetColumn(f.Part<TextBlock>("PART_Message")));
        Assert.Equal(1, Grid.GetColumn(f.Part<Button>("PART_CancelButton")));
        Assert.Equal(2, Grid.GetColumn(f.Part<ContentPresenter>("PART_Secondary")));
        Assert.Equal(3, Grid.GetColumn(f.Part<Button>("PART_PrimaryButton")));
        Assert.True(f.Part<TextBlock>("PART_Message").IsVisible);
        Assert.Equal("Save Changes (Ctrl+S)", ToolTip.GetTip(f.Part<Button>("PART_PrimaryButton")));
        Assert.Equal("Cancel (Esc)", ToolTip.GetTip(f.Part<Button>("PART_CancelButton")));
        Assert.Equal("Edit Test Equipment", f.Part<TextBlock>("PART_Title").Text);
    }

    [AvaloniaFact]
    public void Ctrl_S_and_Ctrl_Enter_save_but_not_while_the_primary_button_is_disabled()
    {
        using var f = new Fixture();
        f.Press(f.Box, PhysicalKey.S, RawInputModifiers.Control);
        f.Press(f.Box, PhysicalKey.Enter, RawInputModifiers.Control);
        Assert.Equal(2, f.Saved);

        f.Sheet.IsPrimaryEnabled = false;
        f.Press(f.Box, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(2, f.Saved);
    }

    [AvaloniaFact]
    public void The_keys_belong_to_the_sheet_only_while_the_focus_is_in_it()
    {
        using var f = new Fixture();
        f.Press(f.PageBox, PhysicalKey.S, RawInputModifiers.Control);
        f.Press(f.PageBox, PhysicalKey.Escape);
        Assert.Equal(0, f.Saved);
        Assert.Equal(0, f.Cancelled);
    }

    [AvaloniaFact]
    public void Esc_closes_at_once_when_nothing_changed()
    {
        using var f = new Fixture();
        f.Press(f.Box, PhysicalKey.Escape);
        Assert.Equal(1, f.Cancelled);
        Assert.False(f.Sheet.IsConfirmingDiscard);
    }

    [AvaloniaFact]
    public void Closing_with_unsaved_changes_asks_first_Esc_keeps_editing_and_Discard_cancels()
    {
        using var f = new Fixture();
        f.Sheet.IsDirty = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.Part<TextBlock>("PART_UnsavedHint").IsVisible);

        f.Press(f.Box, PhysicalKey.Escape);
        Assert.Equal(0, f.Cancelled);
        Assert.True(f.Sheet.IsConfirmingDiscard);
        Assert.True(f.Part<Grid>("PART_DiscardBar").IsVisible);
        Assert.False(f.Part<Grid>("PART_Footer").IsVisible);

        // Ctrl+S does nothing while the question shows; Esc answers Keep Editing
        f.Press(f.Part<Button>("PART_KeepEditingButton"), PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(0, f.Saved);
        f.Press(f.Part<Button>("PART_KeepEditingButton"), PhysicalKey.Escape);
        Assert.False(f.Sheet.IsConfirmingDiscard);
        Assert.Equal(0, f.Cancelled);

        // The Cancel button asks the same question; Discard closes without saving
        f.Part<Button>("PART_CancelButton").Command!.Execute(null);
        Assert.True(f.Sheet.IsConfirmingDiscard);
        f.Part<Button>("PART_DiscardButton").Command!.Execute(null);
        Assert.Equal(1, f.Cancelled);
        Assert.False(f.Sheet.IsConfirmingDiscard);
    }

    [AvaloniaFact]
    public void An_open_drop_down_gets_Esc_first()
    {
        using var f = new Fixture();
        var combo = f.Sheet.GetVisualDescendants().OfType<ComboBox>().Single();
        combo.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        f.Press(combo, PhysicalKey.Escape);
        Assert.Equal(0, f.Cancelled);
    }

    [AvaloniaFact]
    public void The_menu_button_shows_only_with_menu_items()
    {
        using var f = new Fixture();
        Assert.False(f.Part<Button>("PART_MenuButton").IsVisible);
        f.Sheet.MenuItems.Add(new MenuItem { Header = "Delete" });
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.Part<Button>("PART_MenuButton").IsVisible);
        Assert.IsType<MenuFlyout>(f.Part<Button>("PART_MenuButton").Flyout);
    }

    [Fact]
    public void The_state_opens_one_editor_and_reports_how_it_closed()
    {
        var state = new SideSheetState<string>();
        var closed = new List<(string, bool)>();
        Assert.False(state.IsOpen);

        state.Open("first", (e, saved) => closed.Add((e, saved)));
        Assert.True(state.IsOpen);
        state.Close(saved: true);
        state.Close(saved: true);   // nothing open: nothing happens

        Assert.False(state.IsOpen);
        Assert.Null(state.Editor);
        Assert.Equal([("first", true)], closed);
    }
}
