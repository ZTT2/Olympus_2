using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>Dialog keys (Controls/DialogKeys.cs) with a dialog footer: Enter, Esc and Ctrl+S as a dialog sees them.</summary>
public class DialogKeysTests
{
    /// <summary>A dialog with a single-line box, a multi-line box, a drop-down and a footer, in a plain window.</summary>
    private sealed class Fixture : IDisposable
    {
        public int Saved;
        public int Cancelled;
        public readonly TextBox SingleLine = new();
        public readonly TextBox MultiLine = new() { AcceptsReturn = true };
        public readonly ComboBox DropDown = new() { ItemsSource = new[] { "Daily", "Weekly" } };
        public readonly Window Window;

        public Fixture()
        {
            var save = new RelayCommand(() => Saved++);
            var cancel = new RelayCommand(() => Cancelled++);
            var dialog = new UserControl
            {
                Content = new StackPanel
                {
                    Children =
                    {
                        SingleLine, MultiLine, DropDown,
                        new DialogFooter { PrimaryText = "Save", PrimaryCommand = save, CancelCommand = cancel }
                    }
                }
            };
            DialogKeys.SetSaveCommand(dialog, save);
            DialogKeys.SetCancelCommand(dialog, cancel);
            Window = new Window { Width = 900, Height = 600, Content = dialog };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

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
    public void Enter_in_a_dialog_opened_over_another_runs_only_the_inner_primary_button()
    {
        // The black-out editor opens inside Save Series: both dialogs are in one window, each with a Primary button.
        int outerSaved = 0, innerSaved = 0;
        var outerSave = new RelayCommand(() => outerSaved++);
        var innerSave = new RelayCommand(() => innerSaved++);
        var close = new RelayCommand(() => { });
        var innerBox = new TextBox();
        var inner = new UserControl
        {
            Content = new StackPanel
            {
                Children = { innerBox, new DialogFooter { PrimaryText = "Done", PrimaryCommand = innerSave, CancelCommand = close } }
            }
        };
        DialogKeys.SetSaveCommand(inner, innerSave);
        DialogKeys.SetCancelCommand(inner, close);
        var outerBox = new TextBox();
        var outer = new UserControl
        {
            Content = new StackPanel
            {
                Children = { outerBox, new DialogFooter { PrimaryText = "Save", PrimaryCommand = outerSave, CancelCommand = close }, inner }
            }
        };
        DialogKeys.SetSaveCommand(outer, outerSave);
        DialogKeys.SetCancelCommand(outer, close);
        var window = new Window { Width = 900, Height = 600, Content = outer };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            void Enter(Control focus)
            {
                focus.Focus();
                Dispatcher.UIThread.RunJobs();
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
            }

            Enter(innerBox);
            Assert.Equal((0, 1), (outerSaved, innerSaved));

            Enter(outerBox);
            Assert.Equal((1, 1), (outerSaved, innerSaved));
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.IsDefault);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_focus_starts_in_the_first_text_box()
    {
        using var f = new Fixture();
        Assert.True(f.SingleLine.IsFocused);
    }

    [AvaloniaFact]
    public void Enter_in_a_single_line_box_runs_the_primary_button()
    {
        using var f = new Fixture();
        f.Press(f.SingleLine, PhysicalKey.Enter);
        Assert.Equal(1, f.Saved);
        Assert.Equal(0, f.Cancelled);
    }

    [AvaloniaFact]
    public void Enter_in_a_multi_line_box_stays_in_the_box()
    {
        using var f = new Fixture();
        f.Press(f.MultiLine, PhysicalKey.Enter);
        Assert.Equal(0, f.Saved);
        Assert.Contains("\n", f.MultiLine.Text ?? string.Empty);
    }

    [AvaloniaFact]
    public void Escape_runs_cancel()
    {
        using var f = new Fixture();
        f.Press(f.SingleLine, PhysicalKey.Escape);
        Assert.Equal(1, f.Cancelled);
        Assert.Equal(0, f.Saved);
    }

    [AvaloniaFact]
    public void Ctrl_S_runs_save_even_in_a_multi_line_box()
    {
        using var f = new Fixture();
        f.Press(f.MultiLine, PhysicalKey.S, RawInputModifiers.Control);
        Assert.Equal(1, f.Saved);
        Assert.Equal(0, f.Cancelled);
    }

    [AvaloniaFact]
    public void Escape_is_left_to_an_open_drop_down()
    {
        using var f = new Fixture();
        f.DropDown.Focus();
        f.DropDown.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(DialogKeys.HasOpenDropDown((Control)f.Window.Content!));

        f.Press(f.DropDown, PhysicalKey.Escape);
        Assert.Equal(0, f.Cancelled);
    }
}
