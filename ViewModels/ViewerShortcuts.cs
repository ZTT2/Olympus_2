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

    /// <summary>How a shortcut is written in a tooltip: "Esc" for Escape, otherwise the gesture's own text.</summary>
    public static string Text(KeyGesture gesture) =>
        gesture is { Key: Key.Escape, KeyModifiers: KeyModifiers.None } ? "Esc" : gesture.ToString();

    /// <summary>A tooltip with its shortcut in brackets after it ("Play or stop cine (Space)"), or the tip alone.</summary>
    public static string WithShortcut(string tip, KeyGesture? shortcut) =>
        shortcut is null ? tip : $"{tip} ({Text(shortcut)})";
}
