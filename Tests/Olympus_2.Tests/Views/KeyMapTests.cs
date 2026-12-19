using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Views;

/// <summary>The app-wide key map (S10, ViewModels/KeyMap.cs): no key means two things, in the map or on one page.</summary>
public sealed class KeyMapTests
{
    /// <summary>
    /// Page keys bound to two commands in one view, each waiting for the page item that fixes it. When the page wave fixes one, take
    /// it out here (the test fails until then, so the list cannot go stale).
    /// </summary>
    private static readonly string[] KnownPageClashes =
    [
    ];

    [Fact]
    public void No_key_in_the_map_means_two_things()
    {
        Assert.Empty(KeyMap.Conflicts(KeyboardShortcuts.Map));
    }

    [Fact]
    public void Conflicts_finds_a_key_used_twice_in_an_area_and_an_everywhere_key_used_again()
    {
        var area = new[]
        {
            new KeyboardShortcut("Page", ["Ctrl+N"], "New design") { Scope = KeyScope.Page },
            new KeyboardShortcut("Page", ["Cmd+N"], "Start verification") { Scope = KeyScope.Page },
        };
        Assert.Single(KeyMap.Conflicts(area));

        var everywhere = new[] { KeyMap.Search, new KeyboardShortcut("Page", ["Ctrl+K"], "Keep") };
        Assert.Contains("works everywhere", Assert.Single(KeyMap.Conflicts(everywhere)));

        // A key a focused box takes may share its area's key; one shortcut listing a key twice is no conflict.
        var field = new[]
        {
            new KeyboardShortcut("Sim", ["Esc"], "Focus off"),
            new KeyboardShortcut("Sim", ["Esc"], "Cancel rename") { Scope = KeyScope.Field },
            new KeyboardShortcut("Sim", ["Ctrl+1", "Cmd+1"], "First tab"),
        };
        Assert.Empty(KeyMap.Conflicts(field));
    }

    [Fact]
    public void The_hub_and_page_keys_of_later_waves_are_reserved_in_the_map_but_not_listed()
    {
        Assert.Equal("Ctrl+Shift+V", KeyMap.StartVisit.KeyText);
        Assert.Equal("Ctrl+T", KeyMap.StartTest.KeyText);
        Assert.Equal("Ctrl+B", KeyMap.ToggleSitesTree.KeyText);
        Assert.Equal("Ctrl+Shift+W", KeyMap.OpenSiteWorkspace.KeyText);
        Assert.Equal(KeyScope.App, KeyMap.OpenSiteWorkspace.Scope);
        Assert.Null(KeyMap.OpenSiteWorkspace.ReservedFor);                                   // the Dashboard's primary (DSH-01)
        Assert.Contains(KeyMap.OpenSiteWorkspace, KeyboardShortcuts.All);
        // The hub's own keys are listed since the Site Workspace binds them (SWS, wave 2).
        foreach (var hub in new[] { KeyMap.StartVisit, KeyMap.StartTest, KeyMap.ToggleSitesTree })
        {
            Assert.Null(hub.ReservedFor);
            Assert.Contains(hub, KeyboardShortcuts.All);
        }

        // KeyMap.Tabs is now active in the list; Publish remains reserved.
        Assert.Null(KeyMap.Tabs.ReservedFor);
        Assert.Contains(KeyMap.Tabs, KeyboardShortcuts.All);

        foreach (var reserved in new[] { KeyMap.Publish })
        {
            Assert.NotNull(reserved.ReservedFor);
            Assert.Contains(reserved, KeyboardShortcuts.Map);
            Assert.DoesNotContain(reserved, KeyboardShortcuts.All);
            Assert.DoesNotContain(KeyboardShortcuts.Groups().SelectMany(g => g.Items), s => ReferenceEquals(s, reserved));
        }

        // The list shows every named entry that works today, first, in the map's order.
        var listed = KeyMap.Entries.Where(e => e.ReservedFor is null).ToList();
        Assert.Equal(listed, KeyboardShortcuts.All.Take(listed.Count));
        Assert.Equal(KeyMap.Create, KeyboardShortcuts.All.Single(s => s.Area == KeyboardShortcuts.Lists && s.Keys.Contains("Ctrl+N")));
    }

    [Fact]
    public void Matches_reads_cmd_as_ctrl_and_needs_the_exact_modifiers()
    {
        Assert.True(KeyMap.Create.Matches(Key.N, KeyModifiers.Control));
        Assert.True(KeyMap.Create.Matches(Key.N, KeyModifiers.Meta));
        Assert.False(KeyMap.Create.Matches(Key.N, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.True(KeyMap.CreateSecondary.Matches(Key.N, KeyModifiers.Meta | KeyModifiers.Shift));
        Assert.True(KeyMap.Open.Matches(Key.Return, KeyModifiers.None));
        Assert.False(KeyMap.Edit.Matches(Key.F2, KeyModifiers.Alt));
    }

    [Fact]
    public void Tooltips_name_the_key_from_the_map()
    {
        Assert.Equal($"Add a unit ({KeyMap.FormatKey("Ctrl+N")})", KeyMap.Tip("Add a unit", KeyMap.Create));
        Assert.Equal($"Start a verification ({KeyMap.FormatKey("Ctrl+Shift+N")})", new KeyTip("Start a verification", "CreateSecondary").ProvideValue(null!));
        Assert.Same(KeyMap.StartTest, KeyMap.Named(nameof(KeyMap.StartTest)));
        Assert.Throws<ArgumentException>(() => KeyMap.Named("NoSuchKey"));
    }

    [Fact]
    public void FormatKey_and_TabIndex_handle_macos_and_windows()
    {
        Assert.Equal("⌘N", KeyMap.FormatKey("Ctrl+N", isMacOs: true));
        Assert.Equal("⌘⇧N", KeyMap.FormatKey("Ctrl+Shift+N", isMacOs: true));
        Assert.Equal("⌥←", KeyMap.FormatKey("Alt+Left", isMacOs: true));
        Assert.Equal("⌘1", KeyMap.FormatKey("Ctrl+1", isMacOs: true));
        Assert.Equal("⌘,", KeyMap.FormatKey("Ctrl+,", isMacOs: true));
        Assert.Equal("F5", KeyMap.FormatKey("F5", isMacOs: true));
        Assert.Equal("Ctrl+Shift+N", KeyMap.FormatKey("Ctrl+Shift+N", isMacOs: false));
        Assert.Equal(0, KeyMap.TabIndex(Key.D1, KeyModifiers.Control));
        Assert.Equal(8, KeyMap.TabIndex(Key.D9, KeyModifiers.Meta));
        Assert.Equal(-1, KeyMap.TabIndex(Key.D1, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal(-1, KeyMap.TabIndex(Key.A, KeyModifiers.Control));
    }

    /// <summary>SHD (S10): Start Verification is the Shielding page's second add, its tooltip read from the map through KeyTip.</summary>
    [AvaloniaFact]
    public void Shielding_start_verification_is_the_second_add()
    {
        var view = new Olympus_2.Views.ShieldingView();
        var start = view.GetLogicalDescendants().OfType<Button>()
            .Single(b => ToolTip.GetTip(b) is string tip && tip.StartsWith("Start a new shielding verification"));
        Assert.Equal($"Start a new shielding verification (the design needs barriers) ({KeyMap.FormatKey("Ctrl+Shift+N")})", ToolTip.GetTip(start));
        var list = view.GetLogicalDescendants().OfType<ListBox>().Single(l => l.Name == "VerificationRows");
        Assert.Null(ListShortcuts.GetAddCommand(list));
    }

    [AvaloniaFact]
    public void Ctrl_shift_n_runs_the_second_add_and_ctrl_n_the_first()
    {
        var ran = new List<string>();
        var row = new TextBlock { Text = "row" };
        var panel = new Border { Child = row, Focusable = true };
        ListShortcuts.SetAddCommand(panel, new RelayCommand(() => ran.Add("add")));
        ListShortcuts.SetSecondaryAddCommand(panel, new RelayCommand(() => ran.Add("second")));
        var window = new Window { Width = 300, Height = 200, Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            void Press(Key key, KeyModifiers modifiers) =>
                row.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
            Press(Key.N, KeyModifiers.Control | KeyModifiers.Shift);
            Press(Key.N, KeyModifiers.Control);
            Press(Key.N, KeyModifiers.Meta | KeyModifiers.Shift);
            Press(Key.N, KeyModifiers.Alt);
            Assert.Equal(["second", "add", "second"], ran);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// One meaning per page: in each view's markup, a page key (Ctrl+N, Ctrl+Shift+N, F5, Ctrl+F, Ctrl+P, Ctrl+1 to 9, and the hub's
    /// keys) is bound to one command only, through ListShortcuts or a KeyBinding, HotKey or InputGesture; and only the shell (HomeView)
    /// declares a key that works everywhere.
    /// </summary>
    [Fact]
    public void A_page_binds_each_page_key_to_one_command_and_no_page_takes_an_everywhere_key()
    {
        var pageKeys = KeyboardShortcuts.Map.Where(s => s.Scope == KeyScope.Page).SelectMany(s => s.Gestures).ToHashSet();
        var appKeys = KeyboardShortcuts.Map.Where(s => s.Scope == KeyScope.App).SelectMany(s => s.Gestures).ToHashSet();
        var listKeys = new Dictionary<string, KeyGesture>
        {
            ["ListShortcuts.AddCommand"] = KeyMap.Create.Gestures[0],
            ["ListShortcuts.SecondaryAddCommand"] = KeyMap.CreateSecondary.Gestures[0],
            ["ListShortcuts.ReloadCommand"] = KeyMap.Refresh.Gestures[0],
        };
        var root = RepoRoot.Find();
        var clashes = new List<string>();
        var problems = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(root, "Views"), "*.axaml", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            var bound = new Dictionary<KeyGesture, HashSet<string>>();
            foreach (var element in XDocument.Load(file).Descendants())
            foreach (var attribute in element.Attributes())
            {
                var local = attribute.Name.LocalName;
                KeyGesture gesture;
                string command;
                if (listKeys.TryGetValue(local, out var listKey))
                    (gesture, command) = (listKey, attribute.Value);
                else if (local is "Gesture" or "HotKey" or "InputGesture" && !attribute.Value.StartsWith('{'))
                    (gesture, command) = (KeyboardShortcuts.Normal(KeyGesture.Parse(attribute.Value)),
                        (string?)element.Attribute("Command") ?? (string?)element.Attribute("Click") ?? element.Name.LocalName);
                else continue;

                if (appKeys.Contains(gesture) && name != "HomeView.axaml") problems.Add($"{name}: {gesture} works everywhere");
                if (!pageKeys.Contains(gesture)) continue;
                if (!bound.TryGetValue(gesture, out var commands)) bound[gesture] = commands = [];
                commands.Add(Regex.Replace(command, "\\s+", ""));
            }

            clashes.AddRange(bound.Where(b => b.Value.Count > 1).Select(b => $"{name} {b.Key}"));
        }

        Assert.Empty(problems);
        Assert.Equal(KnownPageClashes.Order(), clashes.Order());
    }

    /// <summary>Ctrl+P publishes (S10): a menu item that shows it is a Publish, except Sim Rad's Preview Image, its own page key.</summary>
    [Fact]
    public void Ctrl_p_is_shown_only_on_publish()
    {
        var root = RepoRoot.Find();
        foreach (var file in Directory.GetFiles(Path.Combine(root, "Views"), "*.axaml", SearchOption.AllDirectories))
        foreach (var item in XDocument.Load(file).Descendants().Where(e => (string?)e.Attribute("InputGesture") == "Ctrl+P"))
            Assert.Contains("Publish", (string?)item.Attribute("Header") ?? "");
        Assert.Contains(KeyboardShortcuts.All, s => s.Area == KeyboardShortcuts.TestDesigner && s.Action == "Publish" && s.Keys.Contains("Ctrl+P"));
    }
}
