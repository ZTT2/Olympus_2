using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// B3.07: the units' KAP and Ka,r display factors in Dose Monitoring's X-ray and fluoroscopy view. Off by default the table shows the values
/// as the units displayed them, with a line naming the factors; Apply Display Factors multiplies each study's KAP and Ka,r by its unit's
/// factor (the stored studies never change). Display Factors… sets them.
/// </summary>
public partial class DosimetryViewModel
{
    public const string DisplayFactorLoad = "the display factors";

    private Dictionary<(int UnitId, string Quantity), DisplayFactor> _displayFactorMap = new();

    /// <summary>The "Apply display factors" switch of the projection view (off: the values as displayed).</summary>
    [ObservableProperty] private bool _applyDisplayFactors;

    partial void OnApplyDisplayFactorsChanged(bool value)
    {
        ApplyMonitoring();
        OnPropertyChanged(nameof(MonitoringSourceText));
    }

    /// <summary>"Display factors: C-arm 1 KAP × 0.92 (…) · …"; empty when no unit in view has one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDisplayFactorText))]
    private string _displayFactorText = string.Empty;

    public bool HasDisplayFactorText => DisplayFactorText.Length > 0;

    /// <summary>Reads the factors of the scope's units (after the studies), then shows the table again.</summary>
    private void LoadDisplayFactorMap()
    {
        var unitIds = _units.Keys.ToList();
        _ = Loading.Run(DisplayFactorLoad, () =>
        {
            var found = new Dictionary<(int, string), DisplayFactor>();
            Attempt(() => found = DisplayFactors.ForUnits(unitIds), "Couldn't read the units' display factors.");
            return found;
        }, found =>
        {
            _displayFactorMap = found;
            ApplyMonitoring();
        });
    }

    /// <summary>The projection studies with their units' factors applied, when the switch is on.</summary>
    private List<DoseMonitoringStudy> WithDisplayFactors(List<DoseMonitoringStudy> projection) =>
        ApplyDisplayFactors && _displayFactorMap.Count > 0 ? projection.Select(s => DisplayFactors.Apply(s, _displayFactorMap)).ToList() : projection;

    /// <summary>The line naming the factors of the units whose projection studies are in view.</summary>
    private void UpdateDisplayFactorText(IEnumerable<DoseMonitoringStudy> projection)
    {
        var parts = projection.Select(s => s.UnitId).Distinct()
            .SelectMany(id => DisplayFactors.Quantities.Select(q => _displayFactorMap.GetValueOrDefault((id, q))).OfType<DisplayFactor>())
            .Select(f => (Label: _units.TryGetValue(f.UnitId, out var u) ? UnitLabel(u) : $"Unit {f.UnitId}", Factor: f))
            .OrderBy(p => p.Label, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => $"{p.Label} {p.Factor.Text}")
            .ToList();
        DisplayFactorText = parts.Count == 0 ? string.Empty
            : (ApplyDisplayFactors ? "Display factors applied to studies on or after the date each was measured: " : "Display factors (not applied): ")
              + string.Join(" · ", parts) + ".";
    }

    /// <summary>Display Factors…: the scope's X-ray and fluoroscopy units with their factors and the ones their tests suggest.</summary>
    [RelayCommand]
    private async Task OpenDisplayFactors()
    {
        if (!CanEdit) return;
        var units = _units.Values.ToList();
        List<DisplayFactorUnit>? rows = null;
        var failure = await AttemptAsync(async () => rows = await Task.Run(() => DisplayFactorsViewModel.Read(units, UnitLabel)),
            "Couldn't read the units' display factors.");
        if (failure is not null || rows is null)
        {
            NotifyUser("Dose Monitoring", failure ?? "Couldn't read the units' display factors.", success: false);
            return;
        }

        var dialog = new DisplayFactorsViewModel(Dialog, rows);
        Dialog.CreateDialog(dialog)
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Dose Monitoring", dialog.Saved == 1 ? "Display factor saved" : $"{dialog.Saved} display factors saved");
                LoadDisplayFactorMap();
            })
            .Show();
    }
}
