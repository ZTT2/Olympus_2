using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;

namespace Olympus_2.ViewModels;

/// <summary>
/// One line of the keyboard shortcuts list: where it works, the key or keys (as shown, such as "Ctrl+N"), and what it does; its
/// <see cref="KeyScope"/> says where the key may be used again, and a reserved one (<see cref="ReservedFor"/>) is kept for a later wave.
/// </summary>
public sealed record KeyboardShortcut(string Area, IReadOnlyList<string> Keys, string Action)
{
    private IReadOnlyList<KeyGesture>? _gestures;
    private int _gesturesVersion = -1;

    /// <summary>Where the key may be used again (<see cref="KeyMap.Conflicts"/>).</summary>
    public KeyScope Scope { get; init; } = KeyScope.Local;

    /// <summary>The item or wave that will use this key; while set, the key is kept free but not shown in the list.</summary>
    public string? ReservedFor { get; init; }

    /// <summary>A focused control that takes this key for itself (<see cref="KeyScope.Field"/>) keeps it; the key works everywhere else.</summary>
    public bool GivesWay { get; init; }

    /// <summary>The shortcut's name for a rebinding (SET.14): its area and action.</summary>
    public string Id => Area + "|" + Action;

    /// <summary>
    /// The user may choose another key (SET.14, Settings › Keyboard shortcuts): the shell's own keys (Everywhere), which one place
    /// handles, except Alt+F4, which the operating system owns.
    /// </summary>
    public bool CanRebind => Scope == KeyScope.App && ReservedFor is null && Area == KeyboardShortcuts.Everywhere && Keys[0] != "Alt+F4";

    /// <summary>The keys in force: the account's own choice (<see cref="ShortcutBindings"/>) or <see cref="Keys"/>.</summary>
    public IReadOnlyList<string> CurrentKeys => ShortcutBindings.KeysFor(this);

    /// <summary>The key gestures of <see cref="CurrentKeys"/> (texts such as "Double-click" left out).</summary>
    public IReadOnlyList<KeyGesture> Gestures
    {
        get
        {
            if (_gestures is null || _gesturesVersion != ShortcutBindings.Version)
            {
                _gestures = CurrentKeys.Select(KeyboardShortcuts.Parse).OfType<KeyGesture>().ToList();
                _gesturesVersion = ShortcutBindings.Version;
            }
            return _gestures;
        }
    }

    /// <summary>True when <paramref name="key"/> with exactly <paramref name="modifiers"/> is one of this shortcut's keys (Cmd read as Ctrl).</summary>
    public bool Matches(Key key, KeyModifiers modifiers)
    {
        var pressed = KeyboardShortcuts.Normal(new KeyGesture(key, modifiers));
        return Gestures.Any(g => g.Equals(pressed));
    }

    /// <summary>The first key as text, for a tooltip or a menu: "Ctrl+N".</summary>
    public string KeyText => CurrentKeys[0];

    /// <summary>The first key formatted for the current platform (e.g. "⌘K" on macOS, "Ctrl+K" elsewhere).</summary>
    public string DisplayKeyText => KeyMap.FormatKey(CurrentKeys[0]);

    /// <summary>All current keys formatted for the current platform.</summary>
    public IReadOnlyList<string> DisplayKeys => CurrentKeys.Select(KeyMap.FormatKey).ToList();
}

/// <summary>The shortcuts of one area, in the order the list shows them.</summary>
public sealed record KeyboardShortcutGroup(string Area, IReadOnlyList<KeyboardShortcut> Items)
{
    /// <summary>The area as a group label shows it (upper case).</summary>
    public string Label => Area.ToUpperInvariant();
}

/// <summary>
/// The one catalogue of Olympus's keyboard shortcuts (glossary: Keyboard shortcuts), shown by Ctrl+/ grouped by area. The shell,
/// dialog and list keys are the named entries of <see cref="KeyMap"/> (the key map, S10); the areas' own keys are listed here. Every
/// key gesture a view declares in its markup (KeyBinding Gesture, HotKey, InputGesture) must be listed (<c>HelpAndShortcutsTests</c>)
/// and no key may mean two things (<c>KeyMapTests</c>); the DICOM Viewer's tool keys come from <see cref="ViewerShortcuts"/>, so the
/// two cannot drift. On a Mac, Cmd stands for Ctrl.
/// </summary>
public static class KeyboardShortcuts
{
    public const string Everywhere = "Everywhere";
    public const string Dialogs = "Dialogs";
    public const string Editors = "Editors (report designer, dose report, shielding)";
    public const string Lists = "Lists";
    public const string TestingDialog = "Testing dialog";
    public const string InputPages = "Input pages (Data Entry)";
    public const string Viewer = "DICOM Viewer";
    public const string TestDesigner = "Test designer";
    public const string Simulation = "Sim Rad";
    public const string SimMed = "Sim Med";
    public const string Cbt = "CBT and videos";
    public const string Dashboard = "Dashboard";

    private static KeyboardShortcut S(string area, string action, params string[] keys) => new(area, keys, action);

    /// <summary>The whole key map: every shortcut of the list (<see cref="All"/>) and the reserved keys of later waves.</summary>
    public static readonly IReadOnlyList<KeyboardShortcut> Map = Build();

    /// <summary>Every shortcut that works today, grouped by area in this order (reserved keys left out).</summary>
    public static readonly IReadOnlyList<KeyboardShortcut> All = Map.Where(s => s.ReservedFor is null).ToList();

    private static List<KeyboardShortcut> Build()
    {
        // The key map's named entries first (Everywhere, Dialogs, Lists, then the reserved page and hub keys), then each area's own.
        var all = new List<KeyboardShortcut>(KeyMap.Entries)
        {
            S(TestingDialog, "Next reading", "Enter"),
            S(TestingDialog, "Save draft", "Ctrl+S"),
            S(TestingDialog, "Complete the test", "Ctrl+Enter"),
            S(TestingDialog, "Go to the next failed or unanswered test", "F8"),
            S(TestingDialog, "Find a reading by its test or field name", "Ctrl+F"),
            S(TestingDialog, "Read the entered values of the section aloud (again: stop)", "Ctrl+R"),
            new(TestingDialog, ["Ctrl+Space"], "Voice entry: hold the key and say the reading or the note") { Scope = KeyScope.Field },
            S(TestingDialog, "Focus mode on or off (the dialog takes the whole screen)", "F11"),
            S(TestingDialog, "Leave focus mode, else close the dialog", "Esc"),

            S(InputPages, "Next cell · previous cell", "Tab", "Shift+Tab"),
            S(InputPages, "One cell down · one cell up", "Enter", "Shift+Enter"),
            S(InputPages, "Next new row of an open table", "Ctrl+Enter"),
            S(InputPages, "Paste a block copied from Excel", "Ctrl+V"),
            S(InputPages, "Undo the last paste or import", "Ctrl+Z"),
            S(InputPages, "Clear the cell · clear the row", "Delete", "Ctrl+Delete"),

            S(Viewer, "Next or previous slice · ten slices", "Up", "Down", "Page Up", "Page Down"),
            S(Viewer, "Play or stop cine", ViewerShortcuts.Text(ViewerShortcuts.ToggleCine)),
            S(Viewer, "Show or hide the image text", ViewerShortcuts.Text(ViewerShortcuts.ToggleImageText)),
            S(Viewer, "Delete the selected measurement", ViewerShortcuts.Text(ViewerShortcuts.DeleteMeasurement)),
            S(Viewer, "CT window presets", "1 to 6"),
        };
        foreach (var (tool, gesture) in ViewerShortcuts.ToolKeys)
            all.Add(S(Viewer, tool == ViewerTool.Pointer ? "Select tool" : $"{tool} tool", ViewerShortcuts.Text(gesture)));

        all.AddRange(
        [
            S(TestDesigner, "Add a new test", "Ctrl+N"),
            S(TestDesigner, "Add a new input", "Ctrl+Shift+I"),
            S(TestDesigner, "Rename the selected test", "F2"),
            S(TestDesigner, "Duplicate the selected test", "Ctrl+D"),
            S(TestDesigner, "Save the draft now (it also saves itself)", "Ctrl+S"),
            S(TestDesigner, "Publish", "Ctrl+P"),
            S(TestDesigner, "Preview and try the draft", "F5"),
            S(TestDesigner, "Undo · redo", "Ctrl+Z", "Ctrl+Y"),
            new(TestDesigner, ["Ctrl+Space"], "Complete a word in a formula box") { Scope = KeyScope.Field },
            S(TestDesigner, "Move the selected test up or down", "Alt+Up", "Alt+Down"),

            S(Simulation, "The page's tabs, in order (Studies, Phantoms, Simulated Units …)", "Ctrl+1", "Ctrl+2", "Ctrl+3", "Ctrl+4"),
            S(Simulation, "New for the tab: study, phantom from selected, simulated unit", "Ctrl+N"),
            S(Simulation, "Duplicate the selected study, phantom or simulated unit", "Ctrl+D"),
            S(Simulation, "Acquire", "Ctrl+Enter"),
            S(Simulation, "Preview Image", "Ctrl+P"),
            S(Simulation, "Reconstruct…", "Ctrl+R"),
            S(Simulation, "Focus Image on · off", "Ctrl+Shift+F", "Esc"),
            S(Simulation, "Workspace menu", "Ctrl+Shift+L"),
            new(Simulation, ["Enter", "Esc"], "Rename a study: keep · cancel") { Scope = KeyScope.Field },

            S(SimMed, "The workspaces, in order (Prepare, Run, Treat, Imaging, Assess, Plan)", "Ctrl+1", "Ctrl+2", "Ctrl+3", "Ctrl+4", "Ctrl+5", "Ctrl+6"),
            S(SimMed, "Start Scenario · End and Save Run · Debrief (the header's main button)", "Ctrl+Shift+Enter"),
            S(SimMed, "Open or close the Resus bay · close it", "Ctrl+B", "Esc"),
            S(SimMed, "Go to the order bar", "Ctrl+L"),
            S(SimMed, "Send the staged vitals to the patient", "Ctrl+Enter"),

            S(Cbt, "One step up the breadcrumb", "Alt+Up"),
            S(Cbt, "Reload the library", "F5"),
            S(Cbt, "Add: the menu of kinds", "Ctrl+N"),
            S(Cbt, "Open the selected row", "Enter", "Double-click"),
            S(Cbt, "Edit the selected row", "F2"),
            S(Cbt, "Delete the selected row (asks first)", "Delete"),
            S(Cbt, "Move the selected row up · down", "Alt+Shift+Up", "Alt+Shift+Down"),
            S(Cbt, "Add a text addendum to the selected block", "Ctrl+Shift+A"),
            S(Cbt, "Video: play or pause", "Space"),
            S(Cbt, "Video: 10 seconds back · on", "Left", "Right"),
            S(Cbt, "Video: sound on or off", "M"),
            S(Cbt, "Video: captions on or off", "C"),
            S(Cbt, "Search results: the previous · next result in the preview", "Up", "Down"),

            S(Dashboard, "Move across the tiles and the chart cards", "Left", "Right", "Up", "Down"),
            S(Dashboard, "Open what a tile, row or bar counts", "Enter"),
            S(Dashboard, "Open the chart card full width (its detail)", "Space"),
            S(Dashboard, "Back from the chart detail or Customise", "Esc"),
            S(Dashboard, "Reload the page", "F5"),
        ]);
        return all;
    }

    /// <summary>The shortcuts by area, in catalogue order.</summary>
    public static IReadOnlyList<KeyboardShortcutGroup> Groups() =>
        All.GroupBy(s => s.Area).Select(g => new KeyboardShortcutGroup(g.Key, g.ToList())).ToList();

    /// <summary>
    /// The gesture a key text stands for, with Cmd read as Ctrl ("Esc", "Ctrl+/", "Ctrl+1" and "Page Up" included); null for a
    /// text that is not one key gesture, such as "Double-click" or "1 to 6".
    /// </summary>
    public static KeyGesture? Parse(string text)
    {
        var parts = text.Replace("Page Up", "PageUp").Replace("Page Down", "PageDown").Split('+');
        if (parts.Any(p => p.Length == 0 || p.Contains(' '))) return null;
        var key = parts[^1] switch
        {
            "Esc" => "Escape",
            "Backspace" => "Back",
            "/" => "OemQuestion",
            "," => "OemComma",
            var k when k.Length == 1 && char.IsDigit(k[0]) => "D" + k,
            var k => k,
        };
        var modifiers = parts[..^1].Select(m => m is "Cmd" or "Meta" ? "Ctrl" : m);
        try
        {
            return Normal(KeyGesture.Parse(string.Join("+", modifiers.Append(key))));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A gesture as the catalogue compares it: Meta (Cmd) read as Ctrl.</summary>
    public static KeyGesture Normal(KeyGesture gesture) =>
        (gesture.KeyModifiers & KeyModifiers.Meta) == 0 ? gesture
            : new KeyGesture(gesture.Key, (gesture.KeyModifiers & ~KeyModifiers.Meta) | KeyModifiers.Control);

    /// <summary>True when the catalogue lists <paramref name="gesture"/> (Meta read as Ctrl).</summary>
    public static bool Contains(KeyGesture gesture)
    {
        var wanted = Normal(gesture);
        return All.SelectMany(s => s.Keys).Select(Parse).Any(g => g is not null && g.Equals(wanted));
    }
}
