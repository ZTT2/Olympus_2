using System;
using System.Collections.Generic;
using Lucide.Avalonia;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>
/// One line of the viewer context menu. <see cref="StartsGroup"/> puts a separator above it;
/// <see cref="IsChecked"/> marks the current tool.
/// </summary>
public sealed record ViewerMenuEntry(string Label, LucideIconKind Icon, Action Run, bool IsChecked = false, bool StartsGroup = false);

/// <summary>
/// What the viewer context menu (right click on a pane) offers, as data: "Delete Measurement" when the click is
/// on a measurement, the ribbon's tools (the same list, so the two cannot drift apart), then "Reset View".
/// <c>DicomImageCanvas</c> turns the entries into a menu.
/// </summary>
public static class ViewerContextMenu
{
    public const string DeleteLabel = "Delete Measurement";
    public const string ResetLabel = "Reset View";

    /// <param name="viewer">The page or window the pane belongs to (its tool is shared by every pane).</param>
    /// <param name="pane">The pane that was clicked.</param>
    /// <param name="under">The measurement under the pointer, if any.</param>
    public static IReadOnlyList<ViewerMenuEntry> Build(DicomViewerViewModel viewer, ViewerPaneViewModel pane, Annotation? under)
    {
        var entries = new List<ViewerMenuEntry>();
        if (under is not null)
            entries.Add(new ViewerMenuEntry(DeleteLabel, LucideIconKind.Trash, () => pane.Remove(under)));

        var first = true;
        foreach (var option in viewer.ToolOptions)
        {
            var tool = option.Tool;
            entries.Add(new ViewerMenuEntry(option.Label, option.Icon, () => viewer.Tool = tool,
                IsChecked: viewer.Tool == tool,
                StartsGroup: option.StartsGroup || (first && entries.Count > 0)));
            first = false;
        }

        // The colour LUTs (grey first) in their own group; the pane's current one is ticked. Choosing one sets it on
        // the active pane, which is the clicked pane (any click on a pane makes it active).
        var firstLut = true;
        foreach (var lut in viewer.LutOptions)
        {
            var choice = lut;
            entries.Add(new ViewerMenuEntry(choice.Name, LucideIconKind.Palette, () => viewer.SetLutCommand.Execute(choice),
                IsChecked: pane.Lut.Name == choice.Name,
                StartsGroup: firstLut));
            firstLut = false;
        }

        entries.Add(new ViewerMenuEntry(ResetLabel, LucideIconKind.RotateCcw, pane.ResetView, StartsGroup: true));
        return entries;
    }
}
