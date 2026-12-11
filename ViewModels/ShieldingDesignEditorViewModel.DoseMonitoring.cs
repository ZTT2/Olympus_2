using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Workload from real dose monitoring (SHD.04): fill the CT workload from the unit's imported studies.</summary>
public partial class ShieldingDesignEditorViewModel
{
    private MeasuredCtWorkload? _measuredWorkload;
    private bool _measuredLoaded;

    /// <summary>"Based on 412 studies, …" after a fill, or why nothing was filled.</summary>
    [ObservableProperty] private string? _doseMonitoringBasis;

    /// <summary>The unit's CT workload from dose monitoring, read once (null when it has no CT studies).</summary>
    internal MeasuredCtWorkload? MeasuredWorkload
    {
        get
        {
            if (_measuredLoaded || _unit.id is not { } unitId) return _measuredWorkload;
            _measuredLoaded = true;
            try
            {
                _measuredWorkload = ShieldingDoseMonitoringWorkload.From(DoseMonitoringStudies.ForUnits([unitId]));
            }
            catch (Microsoft.Data.Sqlite.SqliteException e)
            {
                LogService.Error("Could not read the dose monitoring studies for the shielding workload", e);
            }

            return _measuredWorkload;
        }
    }

    [RelayCommand]
    private void FillFromDoseMonitoring()
    {
        if (IsReadOnly) return;
        if (MeasuredWorkload is not { } w)
        {
            DoseMonitoringBasis = "This unit has no imported CT dose monitoring studies.";
            return;
        }

        MethodInputs.HeadProceduresText = Format(w.HeadPerWeek);
        MethodInputs.BodyProceduresText = Format(w.BodyPerWeek);
        if (w.HeadDlp is { } head) MethodInputs.HeadDlpText = Format(head);
        if (w.BodyDlp is { } body) MethodInputs.BodyDlpText = Format(body);
        DoseMonitoringBasis = w.BasisText;
    }
}
