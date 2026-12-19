using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Practice › Fetal Dose Requests (D-NEW-B3G2a): whether a site sends the patient's MRN, name and birth date with a request.
/// On by default (Zack, 2026-12-19). Off, the site sends its own reference and the sync service refuses patient values. Saved at once, like the other practice switches.
/// </summary>
public partial class AdminViewModel
{
    private bool _loadingFetalDose;

    [ObservableProperty] private bool _fetalPatientDetails;

    private void ApplyFetalDose(bool on)
    {
        _loadingFetalDose = true;
        FetalPatientDetails = on;
        _loadingFetalDose = false;
    }

    partial void OnFetalPatientDetailsChanged(bool value)
    {
        if (_loadingFetalDose) return;
        _ = Try("Fetal dose requests", () => FetalDoseRequests.SetPatientDetails(value),
            value ? "Sites now send the patient's MRN, name and birth date with a fetal dose request (after the next sync)."
                  : "Sites now send only their own reference with a fetal dose request (after the next sync).",
            "Could not save the fetal dose request setting.");
    }
}
