using System;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The shielding design editor's radiographic workload (NCRP 147): the workload distribution, patients per week,
/// workload per patient, beam kVp and tube output. The editor reads these for the barrier calculation, the saved design
/// and the report, and recalculates its barriers on <see cref="Changed"/>. The CT, nuclear medicine and outside-design
/// inputs are <see cref="ShieldingMethodInputsViewModel"/>.
/// </summary>
public sealed partial class RadiographicWorkloadViewModel : ViewModelBase
{
    /// <summary>"Workload distribution fits" or e.g. "100 kVp" (NCRP 147 Table A.1).</summary>
    public const string UseDistributionFits = "Workload distribution fits";

    /// <summary>Below this the tube output (mGy/mA·min at 1 m) is far under the typical 3 to 6 and is most likely a value in mGy/mAs.</summary>
    public const double LowTubeOutput = 0.5;

    /// <summary>
    /// Raised when an input of the radiographic calculation changes, before its own PropertyChanged, so the editor
    /// recalculates at the moment it did when these inputs were its own.
    /// </summary>
    public event EventHandler? Changed;

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    [ObservableProperty] private string? _workloadDistribution;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TotalWorkloadDisplay))]
    private string? _patientsPerWeekText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TotalWorkloadDisplay))]
    private string? _workloadPerPatientText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(BeamKvp), nameof(TransmissionSourceHint))]
    private string? _beamKvpChoice = UseDistributionFits;

    /// <summary>Measured tube output at 1 m, mGy/mA·min.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TubeOutputHint))]
    private string? _tubeOutputText;

    public string[] WorkloadDistributionOptions => ShieldingOptions.WorkloadDistributions;

    public string[] BeamKvpOptions { get; } =
        new[] { UseDistributionFits }.Concat(NcrpTableA1.KvpValues.Select(ShieldingDesignEditorViewModel.KvpLabel)).ToArray();

    public int? BeamKvp => BeamKvpChoice is { } c && c.EndsWith(" kVp", StringComparison.Ordinal) &&
                           int.TryParse(c[..^4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var k)
        ? k
        : null;

    public string TransmissionSourceHint => BeamKvp is { } k
        ? $"α, β, γ from NCRP 147 Table A.1 at {k} kVp" + (NcrpTableA1.IsMolybdenumAnode(k) ? " (Mo-anode fits)" : "")
        : "α, β, γ from the workload-distribution fits in the constants file";

    private UntouchedNumbers? _untouched;

    /// <summary>The stored numbers behind the workload boxes while their text is untouched (A17-07).</summary>
    private UntouchedNumbers Numbers => _untouched ??= new UntouchedNumbers();

    // The numbers the boxes stand for: stored bit for bit while untouched, else the text as typed.
    public double? PatientsPerWeek => Numbers.Value(nameof(PatientsPerWeekText), PatientsPerWeekText, ShieldingDesignEditorViewModel.ParseNumber);
    public double? WorkloadPerPatient => Numbers.Value(nameof(WorkloadPerPatientText), WorkloadPerPatientText, ShieldingDesignEditorViewModel.ParseNumber);
    public double? TubeOutput => Numbers.Value(nameof(TubeOutputText), TubeOutputText, ShieldingDesignEditorViewModel.ParseNumber);

    /// <summary>
    /// Soft warning under the tube-output box when the typed value is above 0 and below <see cref="LowTubeOutput"/>;
    /// null otherwise. It never blocks saving.
    /// </summary>
    public string? TubeOutputHint => TubeOutput is > 0 and < LowTubeOutput
        ? "Low for mGy/mA·min at 1 m (typical 3 to 6). A value in mGy/mAs is multiplied by 60."
        : null;

    /// <summary>Total weekly workload, recalculated as the inputs change.</summary>
    public string TotalWorkloadDisplay => PatientsPerWeek is { } a && WorkloadPerPatient is { } b
        ? (a * b).ToString("0.##", CultureInfo.CurrentCulture) + " mA·min/wk"
        : "—";

    /// <summary>Shows a saved design's workload; numbers are rounded for display and kept as stored until their text changes.</summary>
    public void ShowStored(ShieldingDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        WorkloadDistribution = design.WorkloadDistribution;
        Numbers.Show(nameof(PatientsPerWeekText), design.PatientsPerWeek, ShieldingDesignEditorViewModel.Format(design.PatientsPerWeek), t => PatientsPerWeekText = t);
        Numbers.Show(nameof(WorkloadPerPatientText), design.WorkloadPerPatient, ShieldingDesignEditorViewModel.Format(design.WorkloadPerPatient), t => WorkloadPerPatientText = t);
        BeamKvpChoice = design.BeamKvp is { } kvp && NcrpTableA1.KvpValues.Contains(kvp)
            ? ShieldingDesignEditorViewModel.KvpLabel(kvp)
            : UseDistributionFits;
        Numbers.Show(nameof(TubeOutputText), design.TubeOutput, design.TubeOutput?.ToString("0.######", CultureInfo.CurrentCulture), t => TubeOutputText = t);
    }

    /// <summary>One source location on the drawing: its workload fills in the boxes (a zero leaves a box as it is).</summary>
    public void FillFromSource(double patientsPerWeek, double workloadPerPatient)
    {
        if (patientsPerWeek > 0)
            Numbers.Sync(nameof(PatientsPerWeekText), patientsPerWeek, ShieldingDesignEditorViewModel.Format(patientsPerWeek), PatientsPerWeekText, t => PatientsPerWeekText = t);
        if (workloadPerPatient > 0)
            Numbers.Sync(nameof(WorkloadPerPatientText), workloadPerPatient, ShieldingDesignEditorViewModel.Format(workloadPerPatient), WorkloadPerPatientText, t => WorkloadPerPatientText = t);
    }

    partial void OnWorkloadDistributionChanged(string? value) => OnChanged();
    partial void OnPatientsPerWeekTextChanged(string? value) => OnChanged();
    partial void OnWorkloadPerPatientTextChanged(string? value) => OnChanged();
    partial void OnBeamKvpChoiceChanged(string? value) => OnChanged();
    partial void OnTubeOutputTextChanged(string? value) => OnChanged();
}
