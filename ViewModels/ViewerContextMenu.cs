using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;
using Lucide.Avalonia;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>
/// One line of the viewer context menu. <see cref="StartsGroup"/> puts a separator above it; <see cref="IsChecked"/>
/// marks the current choice (tool, colour LUT); <see cref="Shortcut"/> is shown as its shortcut hint;
/// <see cref="IsDestructive"/> marks an entry that removes something. An entry with <see cref="Children"/> opens a
/// submenu and runs nothing itself. A disabled entry (<see cref="IsEnabled"/> false) says why in its <see cref="ToolTip"/>.
/// </summary>
public sealed record ViewerMenuEntry(string Label, LucideIconKind Icon, Action Run, bool IsChecked = false, bool StartsGroup = false,
    KeyGesture? Shortcut = null, IReadOnlyList<ViewerMenuEntry>? Children = null, bool IsDestructive = false,
    bool IsEnabled = true, string? ToolTip = null)
{
    /// <summary>A submenu entry: its <see cref="Run"/> does nothing.</summary>
    public static ViewerMenuEntry Submenu(string label, LucideIconKind icon, IReadOnlyList<ViewerMenuEntry> children) =>
        new(label, icon, () => { }, Children: children);
}

/// <summary>
/// What the viewer context menu (right click on a pane) offers, as data, in the menu standard's order: the common
/// actions first (the "Choose tool" submenu, built from the same <see cref="DicomViewerViewModel.ToolOptions"/> list as
/// the ribbon's Tools group so the two cannot drift apart, then the "Choose colour" submenu of colour LUTs), then
/// "Reset view", "Key image" and "Set as baseline" (a saved series the viewer may change) and "Export PNG", each with its key, then, when the click is on a measurement with a value, "Send to reading" (a submenu of its values
/// when it has more than one), and last, after a separator, "Delete measurement" when the click is on a measurement.
/// <c>DicomImageCanvas</c> turns the entries into a menu.
/// </summary>
public static class ViewerContextMenu
{
    public const string ToolsLabel = "Choose tool";
    public const string ColourLabel = "Choose colour";
    public const string ResetLabel = "Reset view";
    public const string DeleteLabel = "Delete measurement";
    public const string SendLabel = "Send to reading";
    public const string KeyImageLabel = "Key image";
    public const string BaselineLabel = "Set as baseline";
    public const string ExportLabel = "Export PNG";

    /// <param name="viewer">The page or window the pane belongs to (its tool is shared by every pane).</param>
    /// <param name="pane">The pane that was clicked.</param>
    /// <param name="under">The measurement under the pointer, if any.</param>
    public static IReadOnlyList<ViewerMenuEntry> Build(DicomViewerViewModel viewer, ViewerPaneViewModel pane, Annotation? under)
    {
        var current = viewer.ToolOptions.FirstOrDefault(o => o.Tool == viewer.Tool);
        var tools = viewer.ToolOptions.Select((option, i) =>
        {
            var tool = option.Tool;
            return new ViewerMenuEntry(option.Label, option.Icon, () => viewer.Tool = tool,
                IsChecked: viewer.Tool == tool, StartsGroup: i > 0 && option.StartsGroup, Shortcut: option.Shortcut);
        }).ToList();

        // The colour LUTs (grey first); the pane's current one is ticked. Choosing one sets it on the active pane, which
        // is the clicked pane (any click on a pane makes it active).
        var colours = viewer.LutOptions.Select(lut =>
        {
            var choice = lut;
            return new ViewerMenuEntry(choice.Name, LucideIconKind.Palette, () => viewer.SetLutCommand.Execute(choice),
                IsChecked: pane.Lut.Name == choice.Name);
        }).ToList();

        var entries = new List<ViewerMenuEntry>
        {
            ViewerMenuEntry.Submenu(ToolsLabel, current?.Icon ?? LucideIconKind.MousePointer2, tools),
            ViewerMenuEntry.Submenu(ColourLabel, LucideIconKind.Palette, colours),
            new(ResetLabel, LucideIconKind.RotateCcw, pane.ResetView, StartsGroup: true, Shortcut: ViewerShortcuts.ResetView),
        };
        // The image actions with their keys (DCM-10): Key image and Set as baseline on a saved series the viewer may change, then Export PNG.
        if (pane.HasSavedSeries && viewer.CanEdit)
        {
            entries.Add(new ViewerMenuEntry(KeyImageLabel, LucideIconKind.Star, () => viewer.MarkAsKeyImageCommand.Execute(null),
                IsChecked: pane.IsKeyImage, Shortcut: ViewerShortcuts.KeyImage));
            entries.Add(new ViewerMenuEntry(BaselineLabel, LucideIconKind.CircleCheck, () => viewer.MarkAsBaselineCommand.Execute(null),
                Shortcut: ViewerShortcuts.SetBaseline));
        }
        entries.Add(new ViewerMenuEntry(ExportLabel, LucideIconKind.ImageDown, () => viewer.ExportPngCommand.Execute(null), Shortcut: ViewerShortcuts.ExportPng));
        if (under is { Values.Count: > 0 }) entries.Add(SendEntry(viewer, pane, under));
        if (under is not null)
            entries.Add(new ViewerMenuEntry(DeleteLabel, LucideIconKind.Trash, () => pane.Remove(under), StartsGroup: true,
                Shortcut: ViewerShortcuts.DeleteMeasurement, IsDestructive: true));
        return entries;
    }

    /// <summary>
    /// "Send to reading": enters a value of <paramref name="under"/> in the testing dialog's focused reading. One value is
    /// one entry; several (an ROI's mean, SD, area, min and max) are a submenu, the first the one a plain send uses.
    /// Disabled, with the reason as its tooltip, while no reading is focused.
    /// </summary>
    private static ViewerMenuEntry SendEntry(DicomViewerViewModel viewer, ViewerPaneViewModel pane, Annotation under)
    {
        var enabled = viewer.CanSendToReading;
        var tip = viewer.SendToReadingTip;
        if (under.Values.Count == 1)
        {
            var only = under.Values[0];
            return new ViewerMenuEntry(SendLabel, LucideIconKind.Send, () => viewer.SendToReading(pane, under, only), StartsGroup: true,
                IsEnabled: enabled, ToolTip: tip);
        }
        var children = SendChoices(viewer, pane, under);
        return new ViewerMenuEntry(SendLabel, LucideIconKind.Send, () => { }, StartsGroup: true, Children: children,
            IsEnabled: enabled, ToolTip: tip);
    }

    /// <summary>
    /// One entry per value of <paramref name="annotation"/> ("Mean 12.3 HU", "SD 4.1 HU", ...), each sending that value; disabled
    /// with the reason as tooltip while no reading is focused. The Send to reading submenu and the Measurements tab's Send button.
    /// </summary>
    public static IReadOnlyList<ViewerMenuEntry> SendChoices(DicomViewerViewModel viewer, ViewerPaneViewModel pane, Annotation annotation)
    {
        var enabled = viewer.CanSendToReading;
        var tip = viewer.SendToReadingTip;
        return annotation.Values.Select(value => new ViewerMenuEntry(value.Caption(System.Globalization.CultureInfo.CurrentCulture),
            LucideIconKind.Send, () => viewer.SendToReading(pane, annotation, value), IsEnabled: enabled, ToolTip: tip)).ToList();
    }
}
