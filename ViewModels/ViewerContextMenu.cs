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
/// submenu and runs nothing itself.
/// </summary>
public sealed record ViewerMenuEntry(string Label, LucideIconKind Icon, Action Run, bool IsChecked = false, bool StartsGroup = false,
    KeyGesture? Shortcut = null, IReadOnlyList<ViewerMenuEntry>? Children = null, bool IsDestructive = false)
{
    /// <summary>A submenu entry: its <see cref="Run"/> does nothing.</summary>
    public static ViewerMenuEntry Submenu(string label, LucideIconKind icon, IReadOnlyList<ViewerMenuEntry> children) =>
        new(label, icon, () => { }, Children: children);
}

/// <summary>
/// What the viewer context menu (right click on a pane) offers, as data, in the menu standard's order: the common
/// actions first (the "Choose tool" submenu, built from the same <see cref="DicomViewerViewModel.ToolOptions"/> list as
/// the ribbon's Tools group so the two cannot drift apart, then the "Choose colour" submenu of colour LUTs), then
/// "Reset view", and last, after a separator, "Delete measurement" when the click is on a measurement.
/// <c>DicomImageCanvas</c> turns the entries into a menu.
/// </summary>
public static class ViewerContextMenu
{
    public const string ToolsLabel = "Choose tool";
    public const string ColourLabel = "Choose colour";
    public const string ResetLabel = "Reset view";
    public const string DeleteLabel = "Delete measurement";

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
            new(ResetLabel, LucideIconKind.RotateCcw, pane.ResetView, StartsGroup: true),
        };
        if (under is not null)
            entries.Add(new ViewerMenuEntry(DeleteLabel, LucideIconKind.Trash, () => pane.Remove(under), StartsGroup: true,
                Shortcut: ViewerShortcuts.DeleteMeasurement, IsDestructive: true));
        return entries;
    }
}
