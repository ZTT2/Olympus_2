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

    [AvaloniaTheory]
    [MemberData(nameof(Focused))]
    public void Ctrl_space_opens_it_from_any_control_and_enter_runs_the_row(string kind)
    {
        var clicks = 0;
        Control focused = kind switch
        {
            "box" => new TextBox { Text = "typed" },
            "list" => new ListBox { ItemsSource = new[] { "a", "b" }, SelectedIndex = 0 },
            "button" => new Button { Content = "Press" },
            _ => new CheckBox { Content = "Tick" }
        };
        if (focused is Button button) button.Click += (_, _) => clicks++;
        var (window, bar, view) = Show(focused);
        var before = window.FocusManager!.GetFocusedElement();

        Press(window, PhysicalKey.Space, RawInputModifiers.Control);
        Assert.True(bar.IsOpen);
        Assert.Equal(0, clicks);
        var box = view.FindControl<TextBox>("QueryBox")!;
        Assert.True(box.IsFocused);
        Press(window, PhysicalKey.Space, RawInputModifiers.Control);   // held or pressed again: it stays open, with no space typed
        Assert.True(bar.IsOpen);
        Assert.True(string.IsNullOrEmpty(bar.Query));

        window.KeyTextInput("bet");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Open Beta", Assert.Single(bar.Rows).Title);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["Open Beta"], _ran);
        Assert.False(bar.IsOpen);
        Assert.Same(before, window.FocusManager!.GetFocusedElement());
        if (focused is TextBox typed) Assert.Equal("typed", typed.Text);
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

        Press(window, PhysicalKey.Space, RawInputModifiers.Meta);   // Cmd+Space on a Mac
        Assert.True(bar.IsOpen);
        window.MouseDown(new Avalonia.Point(5, 790), MouseButton.Left);
        window.MouseUp(new Avalonia.Point(5, 790), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(bar.IsOpen);

        Press(window, PhysicalKey.Space, RawInputModifiers.Control);
        var row = view.FindControl<ListBox>("CommandList")!.ContainerFromIndex(2)!;
        var at = Avalonia.VisualExtensions.TranslatePoint(row, new Avalonia.Point(40, row.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Open Gamma"], _ran);
        Assert.False(bar.IsOpen);
    }

    [AvaloniaFact]
    public void A_control_with_its_own_ctrl_space_keeps_it_and_the_second_key_still_opens_the_bar()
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
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space, KeyModifiers = KeyModifiers.Control });
        Assert.False(bar.IsOpen);
    }

    [Fact]
    public void The_key_map_lists_it_and_only_a_focused_box_may_share_its_key()
    {
        Assert.Equal(["Ctrl+Space", "Ctrl+Shift+P"], KeyMap.CommandBar.Keys);
        Assert.Contains(KeyMap.CommandBar, KeyboardShortcuts.All);
        Assert.Contains(KeyMap.CommandBar, ShortcutBindings.Rebindable);
        Assert.Null(ShortcutBindings.Problem(KeyMap.CommandBar, "Ctrl+Space"));
        Assert.Empty(KeyMap.Conflicts(KeyboardShortcuts.Map));
        Assert.Single(KeyMap.Conflicts([KeyMap.CommandBar, new KeyboardShortcut("Page", ["Ctrl+Space"], "Other")]));
    }
}
