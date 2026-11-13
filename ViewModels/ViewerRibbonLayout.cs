using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels;

/// <summary>A ribbon group: its title and the view-model members its controls use.</summary>
public sealed record RibbonGroupInfo(string Title, IReadOnlyList<string> CommandNames);

/// <summary>A ribbon tab and its ribbon groups, left to right.</summary>
public sealed record RibbonTabInfo(string Name, IReadOnlyList<RibbonGroupInfo> Groups);

/// <summary>
/// What the DICOM Viewer's ribbon holds: tabs → ribbon groups → the <see cref="DicomViewerViewModel"/> members their
/// controls use (commands, or the property a tool list or toggle binds). <c>DicomViewerView.axaml</c> builds the
/// ribbon in this order; the tests use this list to check that no former toolbar command was lost and that every name
/// is a real member of the view model. The Tools group shows <see cref="DicomViewerViewModel.ToolOptions"/>, the list the
/// viewer context menu's "Choose tool" submenu is built from too.
/// <list type="bullet">
/// <item>Home: the everyday tools (Series: import and the series picker; Tools; View: reset, cine).</item>
/// <item>Layout: panes, synchronisation, the side panel.</item>
/// <item>Image: window/level and colour, display (invert, image text), the saved image actions, export.</item>
/// </list>
/// </summary>
public static class ViewerRibbonLayout
{
    public const string HomeTab = "Home";
    public const string LayoutTab = "Layout";
    public const string ImageTab = "Image";

    /// <summary>The ribbon's tabs; a hosted viewer (viewer window for saved series) has no Series group and no Save to unit….</summary>
    public static IReadOnlyList<RibbonTabInfo> TabsFor(bool isHosted)
    {
        var home = new List<RibbonGroupInfo>();
        if (!isHosted)
            home.Add(new RibbonGroupInfo("Series", new[]
            {
                nameof(DicomViewerViewModel.ImportFilesCommand), nameof(DicomViewerViewModel.ImportFolderCommand),
                nameof(DicomViewerViewModel.ToggleSeriesExpandedCommand), nameof(DicomViewerViewModel.OpenSliceCommand),
            }));
        home.Add(new RibbonGroupInfo("Tools", new[] { nameof(DicomViewerViewModel.SelectedToolOption) }));
        home.Add(new RibbonGroupInfo("View", new[]
        {
            nameof(DicomViewerViewModel.ResetViewCommand), nameof(DicomViewerViewModel.ToggleCineCommand),
        }));

        var saved = new List<string>();
        if (!isHosted) saved.Add(nameof(DicomViewerViewModel.SaveToUnitCommand));
        saved.AddRange(new[]
        {
            nameof(DicomViewerViewModel.CompareWithBaselineCommand), nameof(DicomViewerViewModel.MarkAsKeyImageCommand),
            nameof(DicomViewerViewModel.MarkAsBaselineCommand),
        });

        return new List<RibbonTabInfo>
        {
            new(HomeTab, home),
            new(LayoutTab, new[]
            {
                new RibbonGroupInfo("Panes", new[] { nameof(DicomViewerViewModel.SetLayoutCommand) }),
                new RibbonGroupInfo("Sync", new[]
                {
                    nameof(DicomViewerViewModel.SyncSlices), nameof(DicomViewerViewModel.SyncWindow),
                    nameof(DicomViewerViewModel.SyncZoom),
                }),
                new RibbonGroupInfo("Side panel", new[]
                {
                    nameof(DicomViewerViewModel.ToggleExpandSidePanelCommand), nameof(DicomViewerViewModel.PopOutSidePanelCommand),
                    nameof(DicomViewerViewModel.DockSidePanelCommand),
                }),
            }),
            new(ImageTab, new[]
            {
                new RibbonGroupInfo("Window", new[]
                {
                    nameof(DicomViewerViewModel.ApplyPresetCommand), nameof(DicomViewerViewModel.SavePresetCommand),
                    nameof(DicomViewerViewModel.DeletePresetCommand), nameof(DicomViewerViewModel.SelectedLut),
                    nameof(DicomViewerViewModel.NudgeWindowCommand),
                }),
                new RibbonGroupInfo("Display", new[]
                {
                    nameof(DicomViewerViewModel.ToggleInvertCommand), nameof(DicomViewerViewModel.ToggleImageTextCommand),
                }),
                new RibbonGroupInfo("Saved image", saved),
                new RibbonGroupInfo("Export", new[] { nameof(DicomViewerViewModel.ExportPngCommand) }),
            }),
        };
    }

    /// <summary>Every member name the page's ribbon uses (the page has every group).</summary>
    public static IReadOnlyList<string> AllCommandNames() =>
        TabsFor(isHosted: false).SelectMany(t => t.Groups).SelectMany(g => g.CommandNames).ToList();
}
