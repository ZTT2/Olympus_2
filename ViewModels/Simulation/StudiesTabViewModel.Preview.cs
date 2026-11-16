using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>The Studies tab's preview pane: one live pane (the BlackoutEditor pattern), the recipe and the key facts of the selected study.</summary>
public sealed partial class StudiesTabViewModel
{
    private int _previewVersion;

    /// <summary>
    /// The live pane of the preview: the selected study's default reconstruction (scroll through the slices, drag to change
    /// window/level), one pane owned by the tab and disposed with it.
    /// </summary>
    public ViewerPaneViewModel Pane { get; }

    /// <summary>The selected study's images are in <see cref="Pane"/>; otherwise the pane shows its empty state.</summary>
    [ObservableProperty] private bool _hasPreviewImages;

    /// <summary>The loading of the selected study's images into the pane (tests await it).</summary>
    public Task PreviewTask { get; private set; } = Task.CompletedTask;

    partial void OnSelectedStudyChanged(StudyRow? value)
    {
        PreviewTask = ShowPreviewObservedAsync(value);
        RaiseRowActions();
    }

    /// <summary>The preview's load, observed: a failure is logged and toasted and the pane shows its empty state.</summary>
    private async Task ShowPreviewObservedAsync(StudyRow? row)
    {
        if (!await TryAsync("Preview", () => ShowPreviewAsync(row), failure: "Could not show the study's images.")) HasPreviewImages = false;
    }

    /// <summary>Loads the selected study's default reconstruction into the pane; a later selection wins.</summary>
    private async Task ShowPreviewAsync(StudyRow? row)
    {
        var version = ++_previewVersion;
        if (row?.ReconstructionFolder is not { } folder)
        {
            HasPreviewImages = false;
            return;
        }
        var scan = await DicomSeriesLoader.ScanAsync([folder], null, CancellationToken.None);
        DeleteTempFolders(scan);
        if (_disposed || version != _previewVersion) return;
        var series = scan.Series.OrderByDescending(s => s.FrameCount).FirstOrDefault();
        HasPreviewImages = series is not null;
        if (series is not null) Pane.Load(series);
    }

    /// <summary>A folder of DICOM files makes no temporary folders; a ZIP would, and the preview keeps nothing.</summary>
    private static void DeleteTempFolders(SeriesScanResult scan)
    {
        foreach (var folder in scan.TempFolders) TryDeleteFolder(folder);
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true);
        }
        catch (System.IO.IOException e)
        {
            Services.LogService.Warn($"Could not delete the temporary folder {folder}", e);
        }
    }

    private void DisposePreview()
    {
        _previewVersion++;
        Pane.Dispose();
    }
}
