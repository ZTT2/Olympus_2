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
    public static string Text(KeyGesture gesture) =>
        gesture is { Key: Key.Escape, KeyModifiers: KeyModifiers.None } ? "Esc" : gesture.ToString();

    /// <summary>A tooltip with its shortcut in brackets after it ("Play or stop cine (Space)"), or the tip alone.</summary>
    public static string WithShortcut(string tip, KeyGesture? shortcut) =>
        shortcut is null ? tip : $"{tip} ({Text(shortcut)})";
}
