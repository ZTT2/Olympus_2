using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingVerificationEditorViewModel
{
    // ------------------------------------------------------------------ setup

    public IReadOnlyList<string> MethodOptions => VerificationMethods.All;
    public IReadOnlyList<string> DetectionModeOptions => DetectionModes.All;
    public IReadOnlyList<string> ReadingUnitOptions => IsXRayMethod ? ReadingUnits.IntegrateUnits : ReadingUnits.RateUnits;

    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private string? _surveyor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckSourceMethod), nameof(IsXRayMethod), nameof(ReadingUnitOptions), nameof(ShowPlanner))]
    private string _method = VerificationMethods.CheckSource;

    public bool IsCheckSourceMethod => Method == VerificationMethods.CheckSource;
    public bool IsXRayMethod => Method == VerificationMethods.XRayBeam;

    public BulkObservableCollection<TestInstrument> CheckSources { get; } = new();
    public BulkObservableCollection<TestInstrument> Meters { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEditCheckSource))]
    private TestInstrument? _selectedCheckSource;

    [ObservableProperty] private TestInstrument? _selectedMeter;

    public bool CanEditCheckSource => IsEditable && SelectedCheckSource is not null;

    /// <summary>The check source as recorded on the verification (its snapshot) with the activity on the survey date.</summary>
    [ObservableProperty] private string _checkSourceText = "No check source chosen.";

    [ObservableProperty] private string _meterText = "No meter chosen.";

    /// <summary>A meter or check source that is (or will be, at the survey date) out of calibration.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasInstrumentWarning))]
    private string? _instrumentWarning;

    public bool HasInstrumentWarning => !string.IsNullOrWhiteSpace(InstrumentWarning);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCountMode), nameof(ReadingUnitNote))]
    private string _readingUnit = ReadingUnits.MicroSievertPerHour;

    /// <summary>The µSv note (<see cref="ReadingUnits.ComparisonNote"/>); null for other units.</summary>
    public string? ReadingUnitNote => ReadingUnits.ComparisonNote(ReadingUnit);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCountMode))]
    private string _detectionMode = DetectionModes.Rate;

    public bool IsCountMode => DetectionMode == DetectionModes.Count;

    [ObservableProperty] private string? _backgroundText;
    [ObservableProperty] private string? _tolerancePercentText;
    [ObservableProperty] private string? _passPercentText;
    [ObservableProperty] private string? _xrayKvpText;
    [ObservableProperty] private string? _xrayMasText;
    [ObservableProperty] private string? _xrayFiltration;
    [ObservableProperty] private string? _notes;

    partial void OnDateChanged(DateTime? value) { UpdateInstrumentTexts(); Changed(setup: true); }
    partial void OnSurveyorChanged(string? value) => Changed();
    partial void OnBackgroundTextChanged(string? value) => Changed(setup: true);
    partial void OnTolerancePercentTextChanged(string? value) => Changed();
    partial void OnPassPercentTextChanged(string? value) => Changed();
    partial void OnXrayKvpTextChanged(string? value) => Changed();
    partial void OnXrayMasTextChanged(string? value) => Changed();
    partial void OnXrayFiltrationChanged(string? value) => Changed();
    partial void OnNotesChanged(string? value) => Changed();

    partial void OnMethodChanged(string value)
    {
        if (_loading) return;
        // Keep the reading unit valid for the method: integrated units for an x-ray exposure, rates or counts for a source.
        if (IsXRayMethod && !ReadingUnits.IsIntegrate(ReadingUnit)) ReadingUnit = ReadingUnits.MicroGray;
        else if (IsCheckSourceMethod && ReadingUnits.IsIntegrate(ReadingUnit)) ReadingUnit = ReadingUnits.MicroSievertPerHour;
        Changed(setup: true);
    }

    partial void OnReadingUnitChanged(string value)
    {
        if (_loading) return;
        DetectionMode = ReadingUnits.ModeFor(value);
        if (SelectedMeter is { } meter) { _v.ReadingUnit = value; _v.UseMeter(meter); }
        Changed(setup: true);
    }

    partial void OnDetectionModeChanged(string value) => Changed(setup: true);

    partial void OnSelectedCheckSourceChanged(TestInstrument? value)
    {
        if (_loading || _suppressSelection || value is null) return;
        _v.UseCheckSource(value);
        UpdateInstrumentTexts();
        Changed(setup: true);
    }

    partial void OnSelectedMeterChanged(TestInstrument? oldValue, TestInstrument? newValue)
    {
        if (_loading || _suppressSelection || newValue is null) return;
        var day = Date ?? DateTime.Today;
        if (newValue.IsExpiredOn(day))
        {
            ValidationMessage = $"{newValue.Label}'s calibration expired on {newValue.CalibrationDueDisplay}. Choose another meter, or record its new calibration on the Test Equipment page.";
            _suppressSelection = true;
            SelectedMeter = oldValue;
            _suppressSelection = false;
            return;
        }

        ValidationMessage = null;
        _v.ReadingUnit = ReadingUnit;
        _v.UseMeter(newValue);
        UpdateInstrumentTexts();
        Changed(setup: true);
    }

    // ------------------------------------------------------------------ survey planner

    [ObservableProperty] private string? _plannerSourceDistanceText = VerificationText.Format(SurveyPlanner.DefaultSourceDistance);
    [ObservableProperty] private string? _plannerDetectorDistanceText = VerificationText.Format(SurveyPlanner.DefaultDetectorDistance);
    [ObservableProperty] private string? _plannerCountTimeText;
    [ObservableProperty] private string? _plannerDetectionLimitText;
    [ObservableProperty] private string? _plannerCountsPerUnitText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPlannerMessage))]
    private string? _plannerMessage;

    public BulkObservableCollection<PlannerRow> PlannerRows { get; } = new();
    public bool ShowPlanner => IsCheckSourceMethod;
    public bool HasPlannerMessage => !string.IsNullOrWhiteSpace(PlannerMessage);

    partial void OnPlannerSourceDistanceTextChanged(string? value) { UpdatePlanner(); Recalculate(); }
    partial void OnPlannerDetectorDistanceTextChanged(string? value) { UpdatePlanner(); Recalculate(); }
    partial void OnPlannerCountTimeTextChanged(string? value) => UpdatePlanner();
    partial void OnPlannerDetectionLimitTextChanged(string? value) => UpdatePlanner();
    partial void OnPlannerCountsPerUnitTextChanged(string? value) => UpdatePlanner();
}
