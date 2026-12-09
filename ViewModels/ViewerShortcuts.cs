using System.Collections.Generic;
using Avalonia.Input;

namespace Olympus_2.ViewModels;

/// <summary>
/// The DICOM Viewer's keyboard shortcuts as data, for the hints only: the ribbon tooltips and the context menu's
/// shortcut column read them here. The keys themselves are handled by <c>DicomViewerView.OnKeyDown</c>.
/// </summary>
public static class ViewerShortcuts
{
    /// <summary>Esc: back to the Select tool.</summary>
    public static readonly KeyGesture ChooseSelectTool = new(Key.Escape);

    /// <summary>Delete (or Backspace): delete the selected measurement.</summary>
    public static readonly KeyGesture DeleteMeasurement = new(Key.Delete);

    /// <summary>Space: play or stop cine in the active pane.</summary>
    public static readonly KeyGesture ToggleCine = new(Key.Space);

    /// <summary>T: show or hide the image text.</summary>
    public static readonly KeyGesture ToggleImageText = new(Key.T);

    // The page and image action keys below are also KeyMap entries (the list and the page header read those); ViewerToolKeysTests
    // keeps the two equal. They are written out here, not read from KeyMap, so the two static classes never wait on each other.

    /// <summary>0: reset zoom, pan and window of the active pane (<see cref="KeyMap.ViewerResetView"/>).</summary>
    public static readonly KeyGesture ResetView = new(Key.D0);

    /// <summary>K: mark the slice shown as a key image, or clear it (<see cref="KeyMap.ViewerKeyImage"/>).</summary>
    public static readonly KeyGesture KeyImage = new(Key.K);

    /// <summary>B: set the saved test series shown as its baseline (<see cref="KeyMap.ViewerSetBaseline"/>).</summary>
    public static readonly KeyGesture SetBaseline = new(Key.B);

    /// <summary>Ctrl+E: export the active pane's image as PNG (<see cref="KeyMap.ViewerExportPng"/>).</summary>
    public static readonly KeyGesture ExportPng = new(Key.E, KeyModifiers.Control);

    /// <summary>Ctrl+S: Save series (the page only, <see cref="KeyMap.ViewerSaveSeries"/>).</summary>
    public static readonly KeyGesture SaveSeries = new(Key.S, KeyModifiers.Control);

    /// <summary>Ctrl+O: Import (the page only, <see cref="KeyMap.ViewerImport"/>).</summary>
    public static readonly KeyGesture Import = new(Key.O, KeyModifiers.Control);

    /// <summary>
    /// The one map from tool to its single-key shortcut. The key handler (<c>DicomViewerView.OnKeyDown</c>), the context
    /// menu's shortcut column and the ribbon tooltips all read it (through <see cref="ForTool"/> and <see cref="ToolFor"/>),
    /// so they cannot drift. Text is N: T already shows or hides the image text (<see cref="ToggleImageText"/>).
    /// </summary>
    public static readonly IReadOnlyDictionary<ViewerTool, KeyGesture> ToolKeys = new Dictionary<ViewerTool, KeyGesture>
    {
        [ViewerTool.Pointer] = ChooseSelectTool,
        [ViewerTool.Pan] = new(Key.P),
        [ViewerTool.Zoom] = new(Key.Z),
        [ViewerTool.Distance] = new(Key.D),
        [ViewerTool.Angle] = new(Key.A),
        [ViewerTool.Ellipse] = new(Key.E),
        [ViewerTool.Rectangle] = new(Key.R),
        [ViewerTool.Freehand] = new(Key.F),
        [ViewerTool.Profile] = new(Key.L),
        [ViewerTool.Probe] = new(Key.X),
        [ViewerTool.Text] = new(Key.N),
    };

    /// <summary>The shortcut that chooses <paramref name="tool"/>, or null when it has none.</summary>
    public static KeyGesture? ForTool(ViewerTool tool) => ToolKeys.TryGetValue(tool, out var gesture) ? gesture : null;

    /// <summary>The tool that <paramref name="key"/> chooses, or null. Any modifier (Ctrl, Alt, Shift, Win) means no tool, so Ctrl+Z and the like keep their meaning.</summary>
    public static ViewerTool? ToolFor(Key key, KeyModifiers modifiers)
    {
        if (modifiers != KeyModifiers.None) return null;
        foreach (var (tool, gesture) in ToolKeys)
            if (gesture.Key == key) return tool;
        return null;
    }

    /// <summary>How a shortcut is written in a tooltip: "Esc" for Escape, otherwise the gesture's own text.</summary>
    public static string Text(KeyGesture gesture) => gesture switch
    {
        { Key: Key.Escape, KeyModifiers: KeyModifiers.None } => "Esc",
        { Key: >= Key.D0 and <= Key.D9, KeyModifiers: KeyModifiers.None } => ((int)(gesture.Key - Key.D0)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => gesture.ToString(),
    };

    /// <summary>A tooltip with its shortcut in brackets after it ("Play or stop cine (Space)"), or the tip alone.</summary>
    public static string WithShortcut(string tip, KeyGesture? shortcut) =>
        shortcut is null ? tip : $"{tip} ({Text(shortcut)})";
}
