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
/// is a real member of the view model.
/// </summary>
public static class ViewerRibbonLayout
{
    /// <summary>The ribbon's tabs; a hosted viewer (viewer window for saved series) has no Series tab and no Save to unit….</summary>
    public static IReadOnlyList<RibbonTabInfo> TabsFor(bool isHosted)
    {
        var tabs = new List<RibbonTabInfo>
        {
            new("Home", new[]
            {
                new RibbonGroupInfo("Tools", new[] { nameof(DicomViewerViewModel.SelectedToolOption) }),
                new RibbonGroupInfo("Window", new[]
                {
                    nameof(DicomViewerViewModel.ApplyPresetCommand), nameof(DicomViewerViewModel.SavePresetCommand),
                    nameof(DicomViewerViewModel.DeletePresetCommand), nameof(DicomViewerViewModel.NudgeWindowCommand),
                    nameof(DicomViewerViewModel.ToggleInvertCommand),
                    nameof(DicomViewerViewModel.ResetViewCommand), nameof(DicomViewerViewModel.ToggleCineCommand),
                }),
            }),
        };
        if (!isHosted)
            tabs.Add(new RibbonTabInfo("Series", new[]
            {
                new RibbonGroupInfo("Import", new[]
                {
                    nameof(DicomViewerViewModel.ImportFilesCommand), nameof(DicomViewerViewModel.ImportFolderCommand),
                }),
                new RibbonGroupInfo("Series", new[]
                {
                    nameof(DicomViewerViewModel.ToggleSeriesExpandedCommand), nameof(DicomViewerViewModel.OpenSliceCommand),
                }),
            }));
        tabs.Add(new RibbonTabInfo("Layout", new[]
        {
            new RibbonGroupInfo("Panes", new[]
            {
                nameof(DicomViewerViewModel.SetLayoutCommand), nameof(DicomViewerViewModel.SyncSlices),
                nameof(DicomViewerViewModel.SyncWindow), nameof(DicomViewerViewModel.SyncZoom),
                nameof(DicomViewerViewModel.ToggleImageTextCommand),
            }),
            new RibbonGroupInfo("Side panel", new[]
            {
                nameof(DicomViewerViewModel.ToggleExpandSidePanelCommand), nameof(DicomViewerViewModel.PopOutSidePanelCommand),
                nameof(DicomViewerViewModel.DockSidePanelCommand),
            }),
        }));
        var saved = new List<string>();
        if (!isHosted) saved.Add(nameof(DicomViewerViewModel.SaveToUnitCommand));
        saved.AddRange(new[]
        {
            nameof(DicomViewerViewModel.CompareWithBaselineCommand), nameof(DicomViewerViewModel.MarkAsKeyImageCommand),
            nameof(DicomViewerViewModel.MarkAsBaselineCommand),
        });
        tabs.Add(new RibbonTabInfo("Image", new[]
        {
            new RibbonGroupInfo("Saved image", saved),
            new RibbonGroupInfo("Export", new[] { nameof(DicomViewerViewModel.ExportPngCommand) }),
        }));
        return tabs;
    }

    /// <summary>Every member name the page's ribbon uses (the page has every tab).</summary>
    public static IReadOnlyList<string> AllCommandNames() =>
        TabsFor(isHosted: false).SelectMany(t => t.Groups).SelectMany(g => g.CommandNames).ToList();
}
