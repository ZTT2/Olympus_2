using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// DOS.17: the CT units' displayed CTDIvol error measured at their last signed test, as a flag under the Dose Monitoring table. The
/// monitored values stay as the scanners reported them; the flag says how far the console was from the measured CTDIvol. Derived
/// when the studies are read: nothing is stored. "Show test corrections" turns the flag off.
/// </summary>
public partial class DosimetryViewModel
{
    public const string DisplayErrorLoad = "the CTDIvol display errors";

    /// <summary>The units' measured CTDIvol display error, by unit id (only units that have one).</summary>
    private Dictionary<int, MeasuredUnitValue> _displayErrors = new();

    /// <summary>The "Show test corrections" switch of the CT monitoring view.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMonitoringCorrection))]
    private bool _showMonitoringCorrections = true;

    /// <summary>"Displayed CTDIvol at the last signed test: CT 1 within 9.4 % (12/06/2026) · …"; empty when no unit in view has one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMonitoringCorrection))]
    private string _monitoringCorrection = string.Empty;

    public bool HasMonitoringCorrection => ShowMonitoringCorrections && MonitoringCorrection.Length > 0;

    /// <summary>True when a CT unit in view has a measured display error (the switch shows then).</summary>
    public bool HasAnyDisplayError => MonitoringCorrection.Length > 0;

    partial void OnMonitoringCorrectionChanged(string value) => OnPropertyChanged(nameof(HasAnyDisplayError));

    /// <summary>Reads the display errors of the units with CT studies (off the UI thread), then shows the flag.</summary>
    private void LoadDisplayErrors(IReadOnlyCollection<DoseMonitoringStudy> studies)
    {
        var unitIds = studies.Where(s => s.Kind == DoseMonitoringStats.KindCt).Select(s => s.UnitId).Distinct().ToList();
        if (unitIds.Count == 0)
        {
            _displayErrors = new Dictionary<int, MeasuredUnitValue>();
            return;
        }

        // An optional flag: a failed read shows no flag (logged) rather than a load error over the table.
        _ = Loading.Run(DisplayErrorLoad, () =>
        {
            var found = new Dictionary<int, MeasuredUnitValue>();
            Attempt(() =>
            {
                foreach (var id in unitIds)
                    if (MeasuredUnitValues.LastCtdiDisplayError(id) is { } error) found[id] = error;
            }, "Couldn't read the CTDIvol display errors of the units' tests.");
            return found;
        }, found =>
        {
            _displayErrors = found;
            UpdateMonitoringCorrection();
        });
    }

    /// <summary>The flag for the units in view (the unit drop-down's choice, or every unit with CT studies).</summary>
    private void UpdateMonitoringCorrection()
    {
        var unitId = MonitoringUnit?.Unit?.id;
        var inView = _monitoringStudies.Where(s => s.Kind == DoseMonitoringStats.KindCt && (unitId is null || s.UnitId == unitId))
            .Select(s => s.UnitId).Distinct().ToList();
        var parts = inView.Where(_displayErrors.ContainsKey)
            .Select(id => (Label: _units.TryGetValue(id, out var u) ? UnitLabel(u) : $"Unit {id}", Error: _displayErrors[id]))
            .OrderBy(p => p.Label, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => CorrectionText(p.Label, p.Error))
            .ToList();
        MonitoringCorrection = parts.Count == 0 || !IsCtMonitoring
            ? string.Empty
            : "Displayed CTDIvol against the measured value at the last signed test: " + string.Join(" · ", parts) +
              ". The values above are as the scanners displayed them; the real CTDIvol may differ by as much.";
    }

    /// <summary>"CT 1 off by up to 9.4 % (12/06/2026)".</summary>
    public static string CorrectionText(string unitLabel, MeasuredUnitValue error) =>
        $"{unitLabel} off by {(error.Value < 0 ? string.Empty : "up to ")}{Math.Abs(error.Value).ToString("0.#", CultureInfo.CurrentCulture)} %" +
        (error.Value < 0 ? " (reads high)" : string.Empty) + $" ({error.DateText})";
}
