using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Imaging workspace (D184): the imaging orders beside one embedded, read-only DICOM viewer. Open images (Treat, the
/// Resus bay's door to CT, or Show here) puts the order's simulated series in that viewer and brings Imaging on screen.
/// </summary>
public sealed partial class SimMedViewModel
{
    /// <summary>What an empty Imaging viewer says.</summary>
    public const string NoImagesShownText = "Pick an order with images ready to show its series here.";

    private DicomViewerViewModel? _imagingViewer;

    /// <summary>
    /// The Imaging workspace's viewer: read-only, inside the page, its ribbon tabs in the workspace's own toolbar (made when first asked for,
    /// disposed with the page). One <c>DicomViewerView</c> shows it, moved between the console and the Imaging window.
    /// </summary>
    public DicomViewerViewModel ImagingViewer => _imagingViewer ??= new DicomViewerViewModel(
        new ViewerHostOptions(ReadOnly: true, SaveAnnotations: false) { InPage = true, Chrome = ViewerChrome.Full })
    {
        EmptyPaneText = NoImagesShownText,
        IsRibbonHostedOutside = true,   // the workspace's own toolbar; Measurements starts closed so the image has the room
    };

    /// <summary>True once a study has been sent to imaging.</summary>
    public bool HasImagingOrders => ImagingOrderRows.Count > 0;

    /// <summary>The order whose series the viewer shows (empty before one is shown).</summary>
    [ObservableProperty] private string _shownImagesTitle = "";

    /// <summary>True once a series is in the viewer.</summary>
    public bool HasShownImages => ShownImagesTitle.Length > 0;

    partial void OnShownImagesTitleChanged(string value) => OnPropertyChanged(nameof(HasShownImages));

    /// <summary>
    /// Opens simulated series folders in the Imaging viewer; tests pass their own. Called by <see cref="ShowOrderImagesAsync"/>.
    /// </summary>
    public Func<IReadOnlyList<string>, Task> OpenImagesInViewer
    {
        get => _openImagesInViewer ?? OpenInImagingViewerAsync;
        set => _openImagesInViewer = value;
    }

    private Func<IReadOnlyList<string>, Task>? _openImagesInViewer;

    /// <summary>Shows <paramref name="folder"/> (the series of the order for <paramref name="study"/>) in the Imaging workspace.</summary>
    private async Task ShowOrderImagesAsync(string study, string folder)
    {
        if (IsDisposed) return;
        if (IsImagingOut) PopOut(SimMedPanel.Imaging);   // its window to the front
        else Workspace = SimMedWorkspace.Imaging;
        ShownImagesTitle = study;
        await OpenImagesInViewer([folder]);
    }

    private Task OpenInImagingViewerAsync(IReadOnlyList<string> paths) => ImagingViewer.OpenSimulatedAsync(paths);

    private void CloseImaging()
    {
        _imagingViewer?.Dispose();
        _imagingViewer = null;
    }
}
