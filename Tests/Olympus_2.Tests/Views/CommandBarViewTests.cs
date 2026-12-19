using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>The command bar over a window: its keys reach it from any focused control, and the keyboard goes back when it closes.</summary>
public sealed class CommandBarViewTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "olympus-command-bar-" + Guid.NewGuid().ToString("N") + ".json");
    private readonly List<string> _ran = [];
    private Window? _window;

    public void Dispose()
    {
        _window?.Close();
        if (File.Exists(_file)) File.Delete(_file);
    }

    /// <summary>A control that uses Ctrl+Space itself.</summary>
    private sealed class KeepsKey : TextBox, IKeepsCtrlSpace
    {
        protected override Type StyleKeyOverride => typeof(TextBox);
        public bool KeepsCtrlSpace(object? source) => true;
    }

    private (Window Window, CommandBarViewModel Bar, CommandBarView View) Show(Control focused)
    {
        string[] titles = ["Open Alpha", "Open Beta", "Open Gamma"];
        var commands = titles.Select(t => new AppCommand(t, t, AppCommands.PageCategory, () => _ran.Add(t)) { Shortcut = KeyMap.Search }).ToList();
        var bar = new CommandBarViewModel(() => commands, () => 7) { Store = new CommandBarStore(() => _file) };
        var view = new CommandBarView { DataContext = bar };
        _window = TestWindows.Show(new Panel { Children = { focused, view } }, 1200, 800);
        focused.Focus();
        Dispatcher.UIThread.RunJobs();
        return (_window, bar, view);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    public static TheoryData<string> Focused => ["box", "list", "button", "check"];

    [AvaloniaFact]
    public void Ctrl_shift_p_opens_it_from_any_control_and_enter_runs_the_row()
    {
        var clicks = 0;
        Control focused = new Button { Content = "Press" };
        if (focused is Button button) button.Click += (_, _) => clicks++;
        var (window, bar, view) = Show(focused);
        var before = window.FocusManager!.GetFocusedElement();

        Press(window, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.True(bar.IsOpen);
        Assert.Equal(0, clicks);
        var box = view.FindControl<TextBox>("QueryBox")!;
        Assert.True(box.IsFocused);
        Press(window, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);   // pressed again: stays open
        Assert.True(bar.IsOpen);
        Assert.True(string.IsNullOrEmpty(bar.Query));

        window.KeyTextInput("bet");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Open Beta", Assert.Single(bar.Rows).Title);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["Open Beta"], _ran);
        Assert.False(bar.IsOpen);
        Assert.Same(before, window.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public void The_arrows_move_escape_and_a_click_outside_close_and_a_click_runs()
    {
        var (window, bar, view) = Show(new TextBox());
        Press(window, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.True(bar.IsOpen);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("Open Beta", bar.Selected!.Title);
        Press(window, PhysicalKey.Escape);
        Assert.False(bar.IsOpen);

        Press(window, PhysicalKey.P, RawInputModifiers.Meta | RawInputModifiers.Shift);   // Cmd+Shift+P on a Mac
        Assert.True(bar.IsOpen);
        window.MouseDown(new Avalonia.Point(5, 790), MouseButton.Left);
        window.MouseUp(new Avalonia.Point(5, 790), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(bar.IsOpen);

        Press(window, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        var row = view.FindControl<ListBox>("CommandList")!.ContainerFromIndex(2)!;
        var at = Avalonia.VisualExtensions.TranslatePoint(row, new Avalonia.Point(40, row.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Open Gamma"], _ran);
        Assert.False(bar.IsOpen);
    }

    [AvaloniaFact]
    public void Ctrl_space_is_free_for_voice_and_autocomplete()
    {
        var (window, bar, _) = Show(new KeepsKey());
        Press(window, PhysicalKey.Space, RawInputModifiers.Control);
        Assert.False(bar.IsOpen);
        Press(window, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.True(bar.IsOpen);
    }

    [AvaloniaFact]
    public void It_stays_closed_while_the_shell_is_locked()
    {
        var (window, bar, _) = Show(new TextBox());
        ((Panel)window.Content!).IsEnabled = false;
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.P, KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift });
        Assert.False(bar.IsOpen);
    }

    [Fact]
    public void The_key_map_lists_it_without_claiming_ctrl_space()
    {
        Assert.Equal(["Ctrl+Shift+P"], KeyMap.CommandBar.Keys);
        Assert.Contains(KeyMap.CommandBar, KeyboardShortcuts.All);
        Assert.Contains(KeyMap.CommandBar, ShortcutBindings.Rebindable);
        Assert.Null(ShortcutBindings.Problem(KeyMap.CommandBar, "Ctrl+Shift+P"));
        Assert.Empty(KeyMap.Conflicts(KeyboardShortcuts.Map));
        Assert.Single(KeyMap.Conflicts([KeyMap.CommandBar, new KeyboardShortcut("Page", ["Ctrl+Shift+P"], "Other")]));
    }
}
