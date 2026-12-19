using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Patient Dose Page… (B3.09): the page and QR poster of one of the scope's X-ray-type units.</summary>
public partial class DosimetryViewModel
{
    /// <summary>The modality groups a patient dose page is for: those that use X-rays.</summary>
    private static readonly string[] ExplainerGroups = ["X-Ray", "Fluoroscopy", "CT", "Mammography", "Dental", "Bone Densitometry"];

    [RelayCommand]
    private void OpenDoseExplainer()
    {
        if (!CanEdit) return;
        var groups = ModalityNames.Groups.Where(g => ExplainerGroups.Contains(g.Group)).SelectMany(g => g.Modalities).ToHashSet();
        var units = _units.Values.Where(u => !u.IsRetired && u.id is not null && ModalityNames.Canonical(u.Modality) is { } m && groups.Contains(m))
            .Select(u => new DoseExplainerUnit(u, UnitLabel(u))).OrderBy(u => u.Label, System.StringComparer.CurrentCultureIgnoreCase).ToList();
        Dialog.CreateDialog(new DoseExplainerViewModel(Dialog, units, _monitoringStudies, MonitoringUnit?.Unit?.id)).Dismissible().Show();
    }
}
