using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;

namespace Olympus_2.ViewModels;

/// <summary>One line of the keyboard shortcuts list: where it works, the key or keys (as shown, such as "Ctrl+N"), and what it does.</summary>
public sealed record KeyboardShortcut(string Area, IReadOnlyList<string> Keys, string Action);

/// <summary>The shortcuts of one area, in the order the list shows them.</summary>
public sealed record KeyboardShortcutGroup(string Area, IReadOnlyList<KeyboardShortcut> Items)
{
    /// <summary>The area as a group label shows it (upper case).</summary>
    public string Label => Area.ToUpperInvariant();
}

/// <summary>
/// The one catalogue of Olympus's keyboard shortcuts (glossary: Keyboard shortcuts), shown by Ctrl+/ grouped by area. Every key
/// gesture a view declares in its markup (KeyBinding Gesture, HotKey, InputGesture) must be listed here (<c>KeyboardShortcutsTests</c>);
/// the DICOM Viewer's tool keys come from <see cref="ViewerShortcuts"/>, so the two cannot drift. On a Mac, Cmd stands for Ctrl.
/// </summary>
public static class KeyboardShortcuts
{
    public const string Everywhere = "Everywhere";
    public const string Dialogs = "Dialogs";
    public const string Lists = "Lists";
    public const string TestingDialog = "Testing dialog";
    public const string InputPages = "Input pages (Data Entry)";
    public const string Viewer = "DICOM Viewer";
    public const string TestDesigner = "Test designer";
    public const string Simulation = "Sim Rad";
    public const string Cbt = "CBT and videos";

    private static KeyboardShortcut S(string area, string action, params string[] keys) => new(area, keys, action);

    /// <summary>Every shortcut, grouped by area in this order.</summary>
    public static readonly IReadOnlyList<KeyboardShortcut> All = Build();

    private static List<KeyboardShortcut> Build()
    {
        var all = new List<KeyboardShortcut>
        {
            S(Everywhere, "Open the user guide for this page (or for the testing dialog)", "F1"),
            S(Everywhere, "Show these keyboard shortcuts", "Ctrl+/"),
            S(Everywhere, "Go to the search box", "Ctrl+K"),
            S(Everywhere, "Pop out this page into a window of its own (not on every page)", "Ctrl+Shift+O"),
            S(Everywhere, "Sign out", "Ctrl+Shift+Q"),
            S(Everywhere, "Exit Olympus (asks first)", "Alt+F4"),

            S(Dialogs, "Save (the dialog's main button)", "Ctrl+S"),
            S(Dialogs, "Press the dialog's main button (not in a box that takes several lines)", "Enter"),
            S(Dialogs, "Close or cancel; unsaved changes are asked about first", "Esc"),
            S(Dialogs, "Save in a side sheet (an editor beside its list; Ctrl+S too)", "Ctrl+Enter"),

            S(Lists, "Add", "Ctrl+N"),
            S(Lists, "Edit the selected row", "F2"),
            S(Lists, "Delete the selected row (asks first)", "Delete"),
            S(Lists, "Reload the list", "F5"),
            S(Lists, "Open the selected row", "Enter", "Double-click"),
            S(Lists, "Go to the list's filter box", "Ctrl+F"),

            S(TestingDialog, "Next reading", "Enter"),
            S(TestingDialog, "Save draft", "Ctrl+S"),
            S(TestingDialog, "Complete the test", "Ctrl+Enter"),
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
            S(TestDesigner, "Publish", "Ctrl+P"),
            S(TestDesigner, "Undo · redo", "Ctrl+Z", "Ctrl+Y"),
            S(TestDesigner, "Complete a word in a formula box", "Ctrl+Space"),
            S(TestDesigner, "Move the selected test up or down", "Alt+Up", "Alt+Down"),

            S(Simulation, "The page's tabs, in order (Studies, Phantoms, Simulated Units …)", "Ctrl+1", "Ctrl+2", "Ctrl+3", "Ctrl+4"),
            S(Simulation, "Acquire", "Ctrl+Enter"),
            S(Simulation, "Preview Image", "Ctrl+P"),
            S(Simulation, "Reconstruct…", "Ctrl+R"),
            S(Simulation, "Focus Image on · off", "Ctrl+Shift+F", "Esc"),
            S(Simulation, "Workspace menu", "Ctrl+Shift+L"),
            S(Simulation, "Rename a study: keep · cancel", "Enter", "Esc"),

            S(Cbt, "One step up the breadcrumb", "Alt+Up"),
            S(Cbt, "Reload the library", "F5"),
            S(Cbt, "Video: play or pause", "Space"),
            S(Cbt, "Video: 10 seconds back · on", "Left", "Right"),
            S(Cbt, "Video: sound on or off", "M"),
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
            "/" => "OemQuestion",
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
