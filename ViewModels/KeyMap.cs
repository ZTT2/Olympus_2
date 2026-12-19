using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Olympus_2.ViewModels;

/// <summary>
/// The kind of key a shortcut is (glossary: Key map), which decides where its key may be used again (<see cref="KeyMap.Conflicts"/>).
/// </summary>
public enum KeyScope
{
    /// <summary>An area's own key (the testing dialog, the DICOM Viewer, a designer): one meaning in its area.</summary>
    Local,

    /// <summary>Works on every page; the shell handles it, so no other shortcut and no page may use the key.</summary>
    App,

    /// <summary>One meaning per page (Ctrl+N, Ctrl+Shift+N, F5, Ctrl+F, Ctrl+P, Ctrl+1 to 9): a page binds it to one command only.</summary>
    Page,

    /// <summary>Acts on the selected row of the list that has the focus (F2, Delete, Enter): each list of a page binds its own.</summary>
    Row,

    /// <summary>A key a focused box takes for itself (rename box, formula box); it may share a key with its area.</summary>
    Field,
}

/// <summary>
/// The app-wide key map (S10, glossary: Key map): one named entry per standard shortcut, which the keyboard shortcuts list (Ctrl+/,
/// <see cref="KeyboardShortcuts"/>), the list keys (<c>ListShortcuts</c>), the shell (HomeView) and tooltips (<c>KeyTip</c>) read, so a
/// key is written once. Reserved entries name keys that a later page wave takes (the Site Workspace's Start Visit and Start Test):
/// they are not in the list yet, but no other shortcut may take their key. <see cref="Conflicts"/> finds two meanings for one key.
/// On a Mac, Cmd stands for Ctrl.
/// </summary>
public static class KeyMap
{
    public const string SiteWorkspace = "Site Workspace";
    public const string EveryPage = "Every page";

    private static KeyboardShortcut K(string area, KeyScope scope, string action, params string[] keys) =>
        new(area, keys, action) { Scope = scope };

    private static KeyboardShortcut Reserved(string area, KeyScope scope, string forItem, string action, params string[] keys) =>
        new(area, keys, action) { Scope = scope, ReservedFor = forItem };

    // Everywhere: the shell's keys (HomeView), never bound by a page.
    public static readonly KeyboardShortcut UserGuide =
        K(KeyboardShortcuts.Everywhere, KeyScope.App, "Open the user guide for this page (or for the testing dialog)", "F1");
    public static readonly KeyboardShortcut ShowShortcuts = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Show these keyboard shortcuts", "Ctrl+/");
    public static readonly KeyboardShortcut Search = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Search sites, units, tests, documents, commands (>), or ask Olympus (?)", "Ctrl+K");

    /// <summary>
    /// The commands-only palette (also available via &gt; in Search). Ctrl+Space is free for voice entry and formula autocomplete.
    /// </summary>
    public static readonly KeyboardShortcut CommandBar =
        new(KeyboardShortcuts.Everywhere, ["Ctrl+Shift+P"], "Open the command palette (commands only; also > in Search)")
            { Scope = KeyScope.App };
    public static readonly KeyboardShortcut PopOut =
        K(KeyboardShortcuts.Everywhere, KeyScope.App, "Pop out this page into a window of its own (not on every page)", "Ctrl+Shift+O");
    public static readonly KeyboardShortcut SwitchSite =
        K(KeyboardShortcuts.Everywhere, KeyScope.App, "Switch site: recent and pinned sites and units (sidebar)", "Ctrl+Shift+S");
    public static readonly KeyboardShortcut CloseWindow = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Close the record tab on screen, or a popped-out page window", "Ctrl+W");

    /// <summary>Record tabs (Q32).</summary>
    public static readonly KeyboardShortcut KeepAsTab =
        K(KeyboardShortcuts.Everywhere, KeyScope.App, "Keep the site, unit or test on screen as a tab", "Ctrl+Shift+T");
    public static readonly KeyboardShortcut NextTab = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Next record tab", "Ctrl+Tab");
    public static readonly KeyboardShortcut PreviousTab = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Previous record tab", "Ctrl+Shift+Tab");
    public static readonly KeyboardShortcut SignOut = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Sign out", "Ctrl+Shift+Q");
    public static readonly KeyboardShortcut OpenSettings = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Open Settings", "Ctrl+,");
    public static readonly KeyboardShortcut Exit = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Exit Olympus (asks first)", "Alt+F4");

    /// <summary>Back and Forward through the pages and records of this sign-in (SHL.05): the header's arrows.</summary>
    public static readonly KeyboardShortcut GoBack =
        K(KeyboardShortcuts.Everywhere, KeyScope.App, "Back to the page or record you had open before", "Alt+Left");
    public static readonly KeyboardShortcut GoForward = K(KeyboardShortcuts.Everywhere, KeyScope.App, "Forward again after Back", "Alt+Right");

    /// <summary>Quick capture (SHL.01): a task, pinned note or message for the site or unit on screen.</summary>
    public static readonly KeyboardShortcut QuickCapture =
        K(KeyboardShortcuts.Everywhere, KeyScope.App, "Quick capture: a task, pinned note or message for the site or unit on screen", "Ctrl+Shift+Space");

    /// <summary>Open Site Workspace (the Dashboard's primary, DSH-01): the shell binds it on every page.</summary>
    public static readonly KeyboardShortcut OpenSiteWorkspace =
        K(KeyboardShortcuts.Everywhere, KeyScope.App, "Open the Site Workspace (the Dashboard's main button)", "Ctrl+Shift+W");

    // Dialogs.
    public static readonly KeyboardShortcut DialogSave = K(KeyboardShortcuts.Dialogs, KeyScope.Local, "Save (the dialog's main button)", "Ctrl+S");
    public static readonly KeyboardShortcut DialogPrimary =
        K(KeyboardShortcuts.Dialogs, KeyScope.Local, "Press the dialog's main button (not in a box that takes several lines)", "Enter");
    public static readonly KeyboardShortcut DialogClose = K(KeyboardShortcuts.Dialogs, KeyScope.Local, "Close or cancel; unsaved changes are asked about first", "Esc");
    public static readonly KeyboardShortcut SideSheetSave =
        K(KeyboardShortcuts.Dialogs, KeyScope.Local, "Save in a side sheet (an editor beside its list; Ctrl+S too)", "Ctrl+Enter");

    // Large editors in the editor frame (Controls/EditorFrame.cs, S11).
    public static readonly KeyboardShortcut EditorSave = K(KeyboardShortcuts.Editors, KeyScope.Local, "Save", "Ctrl+S");
    public static readonly KeyboardShortcut EditorBack =
        K(KeyboardShortcuts.Editors, KeyScope.Local, "Back; unsaved changes are asked about first", "Esc");

    // The DICOM Viewer's page and image actions (DCM-01, DCM-10), handled by DicomViewerView.OnKeyDown; its tool and slice keys are
    // in ViewerShortcuts. Import and Save series work on the page only (a viewer window has neither).
    public static readonly KeyboardShortcut ViewerImport =
        K(KeyboardShortcuts.Viewer, KeyScope.Local, "Import DICOM files, a DICOMDIR or a ZIP (the page's main action)", "Ctrl+O");
    public static readonly KeyboardShortcut ViewerSaveSeries =
        K(KeyboardShortcuts.Viewer, KeyScope.Local, "Save series: the active pane's series, anonymised, to a unit", "Ctrl+S");
    public static readonly KeyboardShortcut ViewerExportPng =
        K(KeyboardShortcuts.Viewer, KeyScope.Local, "Export PNG: the active pane's image with its measurements", "Ctrl+E");
    public static readonly KeyboardShortcut ViewerResetView = K(KeyboardShortcuts.Viewer, KeyScope.Local, "Reset view (fit to pane)", "0");
    public static readonly KeyboardShortcut ViewerKeyImage =
        K(KeyboardShortcuts.Viewer, KeyScope.Local, "Key image: mark the slice shown of a saved series, or clear it", "K");
    public static readonly KeyboardShortcut ViewerSetBaseline =
        K(KeyboardShortcuts.Viewer, KeyScope.Local, "Set as baseline: the saved test series shown", "B");

    // Lists and pages (ListShortcuts): one meaning per page for the page keys, one per list for the row keys.
    /// <summary>Ctrl+N: the page primary's create (on a list, Add).</summary>
    public static readonly KeyboardShortcut Create = K(KeyboardShortcuts.Lists, KeyScope.Page, "Add (the page's main create)", "Ctrl+N");
    /// <summary>Ctrl+Shift+N: the page's second create (Start Verification on Shielding).</summary>
    public static readonly KeyboardShortcut CreateSecondary =
        K(KeyboardShortcuts.Lists, KeyScope.Page, "The second add, where a page has one (such as Start Verification)", "Ctrl+Shift+N");
    public static readonly KeyboardShortcut Edit = K(KeyboardShortcuts.Lists, KeyScope.Row, "Edit the selected row", "F2");
    public static readonly KeyboardShortcut Delete = K(KeyboardShortcuts.Lists, KeyScope.Row, "Delete the selected row (asks first)", "Delete");
    public static readonly KeyboardShortcut Refresh = K(KeyboardShortcuts.Lists, KeyScope.Page, "Reload the list", "F5");
    public static readonly KeyboardShortcut Open = K(KeyboardShortcuts.Lists, KeyScope.Row, "Open the selected row", "Enter", "Double-click");
    public static readonly KeyboardShortcut Filter = K(KeyboardShortcuts.Lists, KeyScope.Page, "Go to the list's filter box", "Ctrl+F");

    // Standard page keys the page waves adopt (S10); listed once a page uses them.
    public static readonly KeyboardShortcut Publish = Reserved(EveryPage, KeyScope.Page, "Page waves (S10)", "Publish", "Ctrl+P");
    public static readonly KeyboardShortcut Save = Reserved(EveryPage, KeyScope.Page, "Page waves (S10, S4 side sheet)", "Save", "Ctrl+S");
    public static readonly KeyboardShortcut OpenInHubOrConfirm =
        K(KeyboardShortcuts.Lists, KeyScope.Row, "Open the selected row in the Site Workspace (in a side sheet: save)", "Ctrl+Enter");
    public static readonly KeyboardShortcut Tabs =
        K(EveryPage, KeyScope.Page, "Switch to tab 1–9 on the current page", "Ctrl+1", "Ctrl+2", "Ctrl+3", "Ctrl+4", "Ctrl+5", "Ctrl+6",
            "Ctrl+7", "Ctrl+8", "Ctrl+9");

    // The Site Workspace hub (standards: The Site Workspace hub; SWS items, wave 2).
    public static readonly KeyboardShortcut StartVisit = K(SiteWorkspace, KeyScope.Page, "Start Visit (on a site)", "Ctrl+Shift+V");
    public static readonly KeyboardShortcut StartTest = K(SiteWorkspace, KeyScope.Page, "Start or Continue Test (on a unit)", "Ctrl+T");
    public static readonly KeyboardShortcut ToggleSitesTree =
        K(SiteWorkspace, KeyScope.Page, "Fold or unfold the Sites and units tree", "Ctrl+B");

    /// <summary>In the list of sites with Show site groups first. Alt+Left does the same there while there is a level to go up to; else it is Back.</summary>
    public static readonly KeyboardShortcut UpOneSiteGroup =
        K(SiteWorkspace, KeyScope.Row, "Go up one site group in the list of sites (Alt+Left too)", "Backspace");

    /// <summary>Every named entry of the map, in declaration order.</summary>
    public static IReadOnlyList<KeyboardShortcut> Entries { get; } =
        typeof(KeyMap).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(KeyboardShortcut))
            .OrderBy(f => f.MetadataToken)
            .Select(f => (KeyboardShortcut)f.GetValue(null)!)
            .ToList();

    /// <summary>The named entry called <paramref name="name"/> (a field of this class, such as "Create"); throws for an unknown name.</summary>
    public static KeyboardShortcut Named(string name) =>
        typeof(KeyMap).GetField(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as KeyboardShortcut
        ?? throw new ArgumentException($"KeyMap has no shortcut called '{name}'.", nameof(name));

    /// <summary>A tooltip that names its key in the platform's notation: "Add a unit (⌘N)" on macOS, "(Ctrl+N)" elsewhere.</summary>
    public static string Tip(string text, KeyboardShortcut shortcut) => $"{text} ({FormatKey(shortcut.CurrentKeys[0])})";

    /// <summary>Formats a shortcut string for the current OS (macOS glyphs like ⌘K, ⌘⇧N, ⌥←; unchanged on Windows/Linux).</summary>
    public static string FormatKey(string key) => FormatKey(key, OperatingSystem.IsMacOS());

    /// <summary>Formats a shortcut string for macOS or non-macOS display.</summary>
    public static string FormatKey(string key, bool isMacOs)
    {
        if (!isMacOs || string.IsNullOrEmpty(key)) return key;
        var parts = key.Replace("Page Up", "Page\u0001Up").Replace("Page Down", "Page\u0001Down").Split('+');
        if (parts.Length == 1)
        {
            return parts[0].Replace('\u0001', ' ') switch
            {
                "Enter" => "↩",
                "Backspace" => "⌫",
                "Delete" => "⌦",
                "Left" => "←",
                "Right" => "→",
                "Up" => "↑",
                "Down" => "↓",
                var single => single
            };
        }
        var mods = string.Concat(parts[..^1].Select(m => m switch
        {
            "Ctrl" or "Cmd" or "Meta" => "⌘",
            "Shift" => "⇧",
            "Alt" => "⌥",
            _ => m + "+"
        }));
        var main = parts[^1].Replace('\u0001', ' ') switch
        {
            "Enter" => "↩",
            "Backspace" => "⌫",
            "Delete" => "⌦",
            "Left" => "←",
            "Right" => "→",
            "Up" => "↑",
            "Down" => "↓",
            "Space" => "Space",
            var k => k
        };
        return mods + main;
    }

    /// <summary>Returns 0–8 when <paramref name="key"/> with <paramref name="modifiers"/> is Cmd/Ctrl+1..9; otherwise -1.</summary>
    public static int TabIndex(Avalonia.Input.Key key, Avalonia.Input.KeyModifiers modifiers)
    {
        var normal = KeyboardShortcuts.Normal(new Avalonia.Input.KeyGesture(key, modifiers));
        if (normal.KeyModifiers != Avalonia.Input.KeyModifiers.Control) return -1;
        return normal.Key is >= Avalonia.Input.Key.D1 and <= Avalonia.Input.Key.D9
            ? (int)normal.Key - (int)Avalonia.Input.Key.D1
            : -1;
    }

    /// <summary>
    /// Every key in <paramref name="shortcuts"/> that means two things: an Everywhere key used again anywhere, or one key for two
    /// shortcuts in one area (keys a focused box takes are left out, also against an Everywhere key that gives way). Each conflict as one line naming the key, area and actions.
    /// </summary>
    public static IReadOnlyList<string> Conflicts(IEnumerable<KeyboardShortcut> shortcuts)
    {
        var uses = shortcuts
            .SelectMany(s => s.Keys.Select(KeyboardShortcuts.Parse).OfType<Avalonia.Input.KeyGesture>().Distinct().Select(g => (Gesture: g, Shortcut: s)))
            .ToList();
        var conflicts = new List<string>();
        foreach (var byKey in uses.GroupBy(u => u.Gesture))
        {
            var all = byKey.Select(u => u.Shortcut).Distinct().ToList();
            var app = all.Where(s => s.Scope == KeyScope.App).ToList();
            var others = app.Count == 0 ? [] : all.Except([app[0]]).Where(s => !(app[0].GivesWay && s.Scope == KeyScope.Field)).ToList();
            if (others.Count > 0)
                conflicts.Add($"{byKey.Key}: works everywhere ({app[0].Action}) but is also {string.Join("; ", others.Select(Describe))}");
            foreach (var inArea in all.Where(s => s.Scope != KeyScope.Field).GroupBy(s => s.Area).Where(g => g.Count() > 1))
                conflicts.Add($"{byKey.Key} in {inArea.Key}: {string.Join("; ", inArea.Select(s => s.Action))}");
        }

        return conflicts.Distinct().ToList();
    }

    private static string Describe(KeyboardShortcut s) => $"{s.Action} ({s.Area})";
}
