using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The Measurements tab's table export (DCM.13) and the ROI histogram switch (DCM.04).
public sealed partial class DicomViewerViewModel
{
    /// <summary>True (the default): each ROI in the Measurements tab shows a histogram of its pixel values (DCM.04).</summary>
    [ObservableProperty] private bool _showRoiHistograms = true;

    /// <summary>The rows of the measurements table: every measurement of every slice of the active pane's series.</summary>
    public IReadOnlyList<MeasurementRow> MeasurementRows() => MeasurementTable.Rows(ActivePane.AllAnnotations());

    [RelayCommand]
    private async Task CopyMeasurements(Control? anchor)
    {
        var rows = MeasurementRows();
        if (rows.Count == 0) { NotifyUser("Measurements", "There are no measurements on this series yet.", success: false); return; }
        var clipboard = TopLevel.GetTopLevel(anchor)?.Clipboard ?? ImageSeriesPicker.MainTopLevel()?.Clipboard;
        if (clipboard is null) { NotifyUser("Measurements", "Could not reach the clipboard.", success: false); return; }
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, MeasurementTable.PasteText(rows, CultureInfo.CurrentCulture));
        NotifyUser("Measurements", $"{rows.Count.Plural("measurement")} copied");
    }

    [RelayCommand]
    private Task SaveMeasurementsCsv(Control? anchor) => TryAsync("Save measurements", async () =>
    {
        var rows = MeasurementRows();
        if (rows.Count == 0) { NotifyUser("Measurements", "There are no measurements on this series yet.", success: false); return; }
        var name = Path.ChangeExtension(SuggestedPngName(), null) + "_measurements.csv";
        var saved = await ExportService.SaveAsync(anchor, "Save measurements", name, ExportService.CsvFile,
            () => Task.FromResult(Encoding.UTF8.GetBytes(MeasurementTable.Csv(rows))));
        if (saved is not null) NotifyUser("Measurements", "Saved: " + saved);
    });
}
