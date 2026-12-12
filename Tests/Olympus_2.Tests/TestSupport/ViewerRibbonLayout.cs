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
/// <item>Home: Tools; Window (preset, colour, window and level); View (reset, cine); Series (the series picker).</item>
/// <item>Layout: panes, MPR, linking (scrolling, window/level, zoom), the side panel.</item>
/// <item>Image: display (invert, image text), this image (key image, baseline, save series, compare), export.</item>
/// <item>Analysis (not in a viewer window): a tile per phantom analysis; the analysis results (QA tab, analyse again, keep ROIs, CSV, fill).</item>
/// </list>
/// Import is not on the ribbon: it is in the side panel's Series tab (<see cref="SeriesTabCommandNames"/>).
/// </summary>
public static class ViewerRibbonLayout
{
    public const string HomeTab = "Home";
    public const string LayoutTab = "Layout";
    public const string ImageTab = "Image";
    public const string AnalysisTab = "Analysis";

    /// <summary>
    /// The commands of the side panel's Series tab (Import… and its menu). A hosted viewer (viewer window for saved
    /// series) has no Series tab.
    /// </summary>
    public static IReadOnlyList<string> SeriesTabCommandNames { get; } = new[]
    {
        nameof(DicomViewerViewModel.ImportFilesCommand), nameof(DicomViewerViewModel.ImportFolderCommand),
    };

    /// <summary>The ribbon's tabs; a hosted viewer (viewer window for saved series) has no Series group and no Save series….</summary>
    public static IReadOnlyList<RibbonTabInfo> TabsFor(bool isHosted)
    {
        var home = new List<RibbonGroupInfo>
        {
            new("Tools", new[] { nameof(DicomViewerViewModel.SelectedToolOption) }),
            new("Window", new[]
            {
                nameof(DicomViewerViewModel.ApplyPresetCommand), nameof(DicomViewerViewModel.SavePresetCommand),
                nameof(DicomViewerViewModel.DeletePresetCommand), nameof(DicomViewerViewModel.SelectedLut),
                nameof(DicomViewerViewModel.NudgeWindowCommand),
            }),
            new("View", new[] { nameof(DicomViewerViewModel.ResetViewCommand), nameof(DicomViewerViewModel.ToggleCineCommand) }),
        };
        if (!isHosted)
            home.Add(new RibbonGroupInfo("Series", new[]
            {
                nameof(DicomViewerViewModel.ToggleSeriesExpandedCommand), nameof(DicomViewerViewModel.OpenSliceCommand),
            }));

        var thisImage = new List<string>
        {
            nameof(DicomViewerViewModel.MarkAsKeyImageCommand), nameof(DicomViewerViewModel.MarkUpKeyImageCommand),
            nameof(DicomViewerViewModel.MarkAsBaselineCommand),
            nameof(DicomViewerViewModel.CompareWithBaselineCommand),
        };
        if (!isHosted) thisImage.Add(nameof(DicomViewerViewModel.SaveToUnitCommand));

        var tabs = new List<RibbonTabInfo>
        {
            new(HomeTab, home),
            new(LayoutTab, new[]
            {
                new RibbonGroupInfo("Panes", new[] { nameof(DicomViewerViewModel.SetLayoutCommand), nameof(DicomViewerViewModel.Compare),
                    nameof(DicomViewerViewModel.ApplyLayoutCommand), nameof(DicomViewerViewModel.SaveLayoutCommand) }),
                new RibbonGroupInfo("MPR", new[]
                {
                    nameof(DicomViewerViewModel.OpenMprCommand), nameof(DicomViewerViewModel.CloseMprCommand),
                    nameof(DicomViewerViewModel.SelectedMprSlab), nameof(DicomViewerViewModel.SelectedMprSlabMode),
                    nameof(DicomViewerViewModel.ResetMprCommand),
                }),
                new RibbonGroupInfo("Link", new[]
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
                new RibbonGroupInfo("Display", new[]
                {
                    nameof(DicomViewerViewModel.ToggleInvertCommand), nameof(DicomViewerViewModel.ToggleImageTextCommand),
                    nameof(DicomViewerViewModel.ShowSliceStrip),
                }),
                new RibbonGroupInfo("This image", thisImage),
                new RibbonGroupInfo("Export", new[] { nameof(DicomViewerViewModel.ExportPngCommand), nameof(DicomViewerViewModel.ExportContactSheetCommand) }),
            }),
        };
        if (!isHosted)
            tabs.Add(new RibbonTabInfo(AnalysisTab, new[]
            {
                new RibbonGroupInfo("Phantom analysis", new[] { nameof(DicomViewerViewModel.RunPhantomAnalysisCommand) }),
                new RibbonGroupInfo("Results", new[] { nameof(DicomViewerViewModel.PhantomAnalysis) }),
            }));
        return tabs;
    }

    /// <summary>Every member name the page's ribbon uses (the page has every group).</summary>
    public static IReadOnlyList<string> AllCommandNames() =>
        TabsFor(isHosted: false).SelectMany(t => t.Groups).SelectMany(g => g.CommandNames).ToList();
}
