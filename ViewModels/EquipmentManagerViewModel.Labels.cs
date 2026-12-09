using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// QR labels of units (glossary: QR label): the units panel's QR Labels menu.
public partial class EquipmentManagerViewModel
{
    /// <summary>QR Labels › Selected unit: a label sheet (PDF) with the selected unit's label.</summary>
    [RelayCommand]
    private Task SaveUnitLabel(Control? anchor) =>
        SelectedUnitItem is { } unit ? SaveUnitLabels(anchor, new[] { unit }, ExportService.UnitLabel(unit)) : Task.CompletedTask;

    /// <summary>QR Labels › Every unit at this site: one label for each unit of the selected site that isn't retired.</summary>
    [RelayCommand]
    private Task SaveSiteLabels(Control? anchor)
    {
        if (SelectedSite is not { } site) return Task.CompletedTask;
        var units = UnitList.Where(u => u.SiteID == site.SiteID && !u.IsRetired)
            .OrderBy(u => u.Modality).ThenBy(u => u.Room).ToList();
        return units.Count == 0 ? Task.CompletedTask : SaveUnitLabels(anchor, units, site.Name ?? "Site");
    }

    private Task SaveUnitLabels(Control? anchor, IReadOnlyList<Units> units, string name) =>
        TryAsync("QR Labels", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Save QR labels", LabelSheetService.FileName(name), ExportService.PdfFile,
                () => Task.Run(() => LabelSheetService.GeneratePdf(RecordLinks.UnitLabels(units))));
            if (saved is not null) NotifyUser("QR Labels", $"{units.Count.Plural("label")} saved: {saved}");
        }, failure: "Could not make the QR labels.");
}
