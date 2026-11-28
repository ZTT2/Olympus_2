using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingDesignEditorViewModel
{
    /// <summary>
    /// The outside, nuclear medicine and CT workload inputs. The editor recalculates its barriers when one that feeds
    /// the calculation changes (<see cref="ShieldingMethodInputsViewModel.Changed"/>).
    /// </summary>
    public ShieldingMethodInputsViewModel MethodInputs { get; }

    // ----- Outside designs (no calculation)
    /// <summary>The design records an outside designer's specification: nothing is calculated.</summary>
    public bool IsOutsideMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodOutside;

    /// <summary>Barrier table heading of the preshielding / K¹sec column, which holds "Specified" for outside designs.</summary>
    public string MethodColumnHeader => IsOutsideMethod ? "SPECIFIED" : IsCtMethod || IsNmMethod ? "METHOD" : "PRESHIELDING / K¹ SEC";

    public string RequiredColumnHeader => IsOutsideMethod ? "REQUIRED (DESIGNER)" : "REQUIRED";

    // ----- Nuclear medicine (TG-108 method)
    /// <summary>The design uses the nuclear medicine (TG-108) method: workload lives on the source locations.</summary>
    public bool IsNmMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodNuclearMedicine;

    /// <summary>Barrier table heading for the design goal: air kerma for x-ray and CT, dose for nuclear medicine.</summary>
    public string DesignGoalHeader => IsNmMethod ? "P (mSv/wk)" : "P (mGy/wk)";

    /// <summary>Nuclides offered for a source location.</summary>
    public IReadOnlyList<string> NuclideOptions => RadionuclideDataService.Names;

    /// <summary>The nuclide a new source location starts with: F-18 for PET units, Tc-99m otherwise.</summary>
    public string DefaultNuclide => Modalities.Is(_unit.Modality, Modalities.NMPET) ? "F-18" : "Tc-99m";

    /// <summary>The footer message when a typed body transmission is not a number above 0 and up to 1.</summary>
    public const string BodyTransmissionProblem = "Body transmission must be a number above 0 and up to 1 (for example 0.64). The nuclide's default is used until it is.";

    /// <summary>The selected source's body transmission as text; blank = the nuclide's default.</summary>
    public string? SelectedSourceBodyTransmissionText
    {
        get => SelectedSource?.BodyTransmission is { } b ? Format(b) : null;
        set
        {
            if (SelectedSource is not { } s) return;
            var typed = ParseNumber(value);
            var valid = typed is > 0 and <= 1;
            s.BodyTransmission = valid ? typed : null;
            // A typed value that is refused says so (A18-32): the nuclide default is used, which the blank box would not show.
            if (!valid && !string.IsNullOrWhiteSpace(value)) ValidationMessage = BodyTransmissionProblem;
            else if (ValidationMessage == BodyTransmissionProblem) ValidationMessage = null;
            OnPropertyChanged();
        }
    }

    /// <summary>Default body transmission shown as a placeholder, e.g. "0.64 (F-18 default)".</summary>
    public string SelectedSourceBodyTransmissionHint => SelectedSource is { } s && RadionuclideDataService.Get(s.Nuclide) is { } n
        ? $"{Format(Math.Round(n.DefaultBodyTransmission, 2))} ({n.Name} default)"
        : "Nuclide default";

    /// <summary>The selected source's activity in mCi, e.g. "= 10 mCi".</summary>
    public string SelectedSourceActivityMciDisplay => SelectedSource is { ActivityMBq: > 0 } s
        ? string.Format(CultureInfo.CurrentCulture, "= {0:0.##} mCi", s.ActivityMBq / 37.0)
        : "";

    // ----- CT workload (NCRP 147 DLP method)
    /// <summary>The design uses the NCRP 147 CT (DLP) method: the CT workload replaces the radiographic one.</summary>
    public bool IsCtMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodCt;

    public bool IsRadiographicMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodRadiographic;

    partial void OnCalculationMethodChanged(string? value)
    {
        // Switching a design to CT pre-fills NCRP 147 Table 5.2 typical values where nothing is entered yet.
        if (IsCtMethod && !IsReadOnly)
        {
            if (string.IsNullOrWhiteSpace(MethodInputs.HeadDlpText)) MethodInputs.HeadDlpText = Format(NcrpCtData.TypicalHeadDlp);
            if (string.IsNullOrWhiteSpace(MethodInputs.BodyDlpText)) MethodInputs.BodyDlpText = Format(NcrpCtData.TypicalBodyDlp);
            if (string.IsNullOrWhiteSpace(MethodInputs.CtContrastPercentText)) MethodInputs.CtContrastPercentText = Format(NcrpCtData.TypicalContrastRepeatPercent);
            MethodInputs.CtKvpChoice ??= KvpLabel(NcrpCtData.DefaultKvp);
        }

        foreach (var row in Barriers)
        {
            row.IsCtMethod = IsCtMethod;
            row.IsNmMethod = IsNmMethod;
            row.IsOutsideMethod = IsOutsideMethod;
        }

        if (IsNmMethod && !IsReadOnly) FillDefaultNuclides();
        Recalculate();
    }

    /// <summary>Source locations of a nuclear medicine design start with the unit's usual nuclide.</summary>
    private void FillDefaultNuclides()
    {
        foreach (var s in Floorplan.Sources.Where(s => string.IsNullOrWhiteSpace(s.Nuclide)))
            s.Nuclide = DefaultNuclide;
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsStatusApproved))]
    private string? _status;
    [ObservableProperty] private string? _designer;
    [ObservableProperty] private string? _workloadDistribution;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TotalWorkloadDisplay))]
    private string? _patientsPerWeekText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TotalWorkloadDisplay))]
    private string? _workloadPerPatientText;

    [ObservableProperty] private string? _notes;

    /// <summary>"Workload distribution fits" or e.g. "100 kVp" (NCRP 147 Table A.1).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(BeamKvp), nameof(TransmissionSourceHint))]
    private string? _beamKvpChoice = UseDistributionFits;

    /// <summary>Measured tube output at 1 m, mGy/mA·min.</summary>
    [ObservableProperty] private string? _tubeOutputText;

    public const string UseDistributionFits = "Workload distribution fits";

    public static string KvpLabel(int kvp) => $"{kvp} kVp";

    public string[] BeamKvpOptions { get; } =
        new[] { UseDistributionFits }.Concat(NcrpTableA1.KvpValues.Select(KvpLabel)).ToArray();

    public int? BeamKvp => BeamKvpChoice is { } c && c.EndsWith(" kVp", StringComparison.Ordinal) &&
                           int.TryParse(c[..^4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var k)
        ? k
        : null;

    public string TransmissionSourceHint => BeamKvp is { } k
        ? $"α, β, γ from NCRP 147 Table A.1 at {k} kVp" + (NcrpTableA1.IsMolybdenumAnode(k) ? " (Mo-anode fits)" : "")
        : "α, β, γ from the workload-distribution fits in the constants file";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage), nameof(HasInfoMessage))]
    private string? _validationMessage;
}
