using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Filing Pack (SHD.15): saves the generic state filing pack PDF of the design as currently entered (any mode), the same way the
/// report is saved.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    [RelayCommand]
    private async Task GenerateFilingPack(Control? anchor)
    {
        ValidationMessage = null;
        InfoMessage = null;
        if (IsExporting) return;

        var design = CurrentDesignSnapshot();
        var image = ExportService.RenderFloorplanPng(Floorplan, UnderlayImage, showGrid: false) ?? ExportService.ToPng(_storedImage);
        var data = new ShieldingReportData(_site, _unit, design, Floorplan.IsEmpty ? null : Floorplan, image);

        var failure = await AttemptAsync(async () =>
        {
            try
            {
                IsExporting = true;
                var path = await ExportService.SaveAsync(anchor, "Save Filing Pack",
                    ExportService.DefaultFileName(_site, _unit, "Shielding Filing Pack", CurrentRevision, ".pdf"),
                    ExportService.PdfFile,
                    () => Task.Run(() => ShieldingReportService.GenerateFilingPackPdf(data with { Letterhead = PracticeBrandManager.LoadLetterhead() })));
                if (path is not null) InfoMessage = $"Filing pack saved to {path}";
            }
            finally
            {
                IsExporting = false;
            }
        }, "Could not create the filing pack.");
        if (failure is not null) ValidationMessage = failure;
    }
}
