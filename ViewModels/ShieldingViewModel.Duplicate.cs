using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Duplicate Design (SHD.01): the selected design copied to another room, then opened for editing.</summary>
public partial class ShieldingViewModel
{
    /// <summary>The Duplicate Design dialog shown last (for tests).</summary>
    internal ShieldingDuplicateDesignViewModel? DuplicateChooser { get; private set; }

    /// <summary>Duplicate shows for anyone who may edit while a design is selected.</summary>
    public bool CanDuplicateDesign => GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);

    [RelayCommand]
    private void DuplicateDesign()
    {
        if (!CanDuplicateDesign || SelectedDesign is not { DesignID: { } id } design || SelectedUnit is not { } unit) return;
        var label = $"{ExportService.UnitLabel(unit)} · {design.Name} · Rev {design.Revision?.ToString(CultureInfo.CurrentCulture) ?? "-"}";
        DuplicateChooser = new ShieldingDuplicateDesignViewModel(Dialog, label, design.Name, SiteList, UnitList, SelectedSite,
            (site, target, name, options) =>
            {
                int? copyId = null;
                var problem = Attempt(() => copyId = ShieldingManager.DuplicateDesign(id, target.id!.Value, name, options),
                    "Could not copy the design.");
                if (problem is not null || copyId is not { } newId) return problem ?? "Could not copy the design.";
                _selectDesignAfterLoad = newId;
                LoadSource();
                NotifyUser("Shielding", $"Copied to {ExportService.UnitLabel(target)} as a draft.");
                if (LoadDesign(newId) is { } copy) OpenEditor(ShieldingEditorMode.Edit, site, target, copy, "Shielding design saved");
                return null;
            });
        Dialog.CreateDialog(DuplicateChooser).Dismissible().Show();
    }

    /// <summary>The Revision History dialog shown last (for tests).</summary>
    internal ShieldingRevisionHistoryViewModel? RevisionHistory { get; private set; }

    /// <summary>Revision history with compare (SHD.02): the selected design's revisions, two side by side.</summary>
    [RelayCommand]
    private void ShowRevisionHistory()
    {
        if (SelectedDesign is not { DesignID: { } id } design) return;
        System.Collections.Generic.List<ShieldingDesign>? revisions = null;
        if (!Try("Shielding", () => revisions = ShieldingManager.GetRevisions(id), failure: "Could not load the revisions.") || revisions is null) return;
        RevisionHistory = new ShieldingRevisionHistoryViewModel(Dialog, design.Name ?? "Shielding design", revisions, id);
        Dialog.CreateDialog(RevisionHistory).Dismissible().Show();
    }
}
