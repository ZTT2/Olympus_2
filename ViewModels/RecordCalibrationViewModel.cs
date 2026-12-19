using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Record Calibration (TEQ-04, TEQ-09), in Test Equipment's side sheet: only the calibration's own fields (calibrated, due
/// one year on, laboratory, certificate number and file), with the status pill the instrument will have once it is saved. Saving
/// adds a row to the instrument's calibration history and gives the instrument the new dates
/// (<see cref="InstrumentCalibrations.Record"/>); past calibrations are kept.
/// </summary>
public partial class RecordCalibrationViewModel : ViewModelBase
{
    private readonly SideSheetState<RecordCalibrationViewModel> _sheet;

    public RecordCalibrationViewModel(SideSheetState<RecordCalibrationViewModel> sheet, TestInstrument instrument)
    {
        _sheet = sheet;
        Instrument = instrument;
        _calibrationDate = Today;
        _calibrationDue = Today.AddYears(1);
        _calibratedBy = instrument.CalibratedBy;
        _uncertaintyLines = CalibrationUncertainty.Of(instrument).Lines;
        _coverageText = instrument.UncertaintyCoverage?.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        // Back from the lab (TEQ.02): recording the calibration marks it returned, and the turnaround is the days it was away.
        _markReturned = instrument.IsAtLab;
        if (instrument.LabSentDate is { } sent && Today >= sent.Date)
            _turnaroundText = ((int)(Today - sent.Date).TotalDays).ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    /// <summary>The instrument is at the lab: the sheet offers "Back from the lab".</summary>
    public bool IsAtLab => Instrument.IsAtLab;

    [ObservableProperty] private bool _markReturned;

    /// <summary>The certificate's calibration factor or coefficient (TEQ.04 charts it; it becomes the instrument's coefficient).</summary>
    [ObservableProperty] private string? _factorText;

    /// <summary>The certificate's uncertainty, one quantity per line ("kVp 1.5 %"; Q40): starts with the instrument's, changed when the new certificate differs.</summary>
    [ObservableProperty] private string? _uncertaintyLines;

    /// <summary>The coverage factor k of the certificate (empty = 2).</summary>
    [ObservableProperty] private string? _coverageText;

    /// <summary>What the calibration cost (TEQ.11).</summary>
    [ObservableProperty] private string? _costText;

    /// <summary>Days at the lab (TEQ.11).</summary>
    [ObservableProperty] private string? _turnaroundText;

    /// <summary>The instrument being calibrated.</summary>
    public TestInstrument Instrument { get; }

    public string Title => $"Record Calibration: {Instrument.Name}";

    /// <summary>The day the resulting status is worked out for (today; settable for tests).</summary>
    public DateTime Today { get; init; } = DateTime.Today;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ResultText), nameof(ResultTone))]
    private DateTime? _calibrationDate;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ResultText), nameof(ResultTone))]
    private DateTime? _calibrationDue;

    [ObservableProperty] private string? _calibratedBy;
    [ObservableProperty] private string? _certificateNumber;
    [ObservableProperty] private string? _notes;

    /// <summary>The certificate file chosen (a local path); copied into the instrument's folder on save.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CertificateFileName), nameof(HasCertificateFile))]
    private string? _certificateFile;

    public string CertificateFileName => CertificateFile is null ? "No file chosen" : Path.GetFileName(CertificateFile);
    public bool HasCertificateFile => CertificateFile is not null;

    /// <summary>The calibration date moves the due date with it (one year on) until the due date is changed by hand.</summary>
    partial void OnCalibrationDateChanged(DateTime? value)
    {
        if (value is { } d && !_dueTouched) SetDueQuietly(d.Date.AddYears(1));
    }

    private bool _dueTouched, _settingDue;

    partial void OnCalibrationDueChanged(DateTime? value)
    {
        if (!_settingDue) _dueTouched = true;
    }

    private void SetDueQuietly(DateTime due)
    {
        _settingDue = true;
        CalibrationDue = due;
        _settingDue = false;
    }

    /// <summary>The status the instrument will show once saved ("Calibrated until 2027-03-01"), as the list's pill words it.</summary>
    public string ResultText => TestInstrument.StateText(TestInstrument.StateOf(CalibrationDue, Today), CalibrationDue, Today);

    /// <summary>The resulting pill's tone (<see cref="StatusBadgeCell"/> tones).</summary>
    public string ResultTone => TestInstrument.StateOf(CalibrationDue, Today) switch
    {
        CalibrationState.Expired => StatusBadgeCell.Bad,
        CalibrationState.DueSoon => StatusBadgeCell.Warn,
        CalibrationState.Current => StatusBadgeCell.Ok,
        _ => StatusBadgeCell.Neutral
    };

    [ObservableProperty] private string? _validationMessage;

    /// <summary>A field changed since the sheet opened: closing it asks first.</summary>
    [ObservableProperty] private bool _isDirty;

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(CalibrationDate) or nameof(CalibrationDue) or nameof(CalibratedBy) or nameof(CertificateNumber)
            or nameof(Notes) or nameof(CertificateFile) or nameof(FactorText) or nameof(CostText) or nameof(TurnaroundText)
            or nameof(UncertaintyLines) or nameof(CoverageText) or nameof(QualityFactorsText))
            IsDirty = true;
    }

    public InstrumentCalibration? Result { get; private set; }

    /// <summary>Uses a file chosen outside the picker (tests, drag and drop).</summary>
    public void UseFile(string path) => CertificateFile = path;

    [RelayCommand]
    private async Task BrowseFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the calibration certificate",
            AllowMultiple = false,
            FileTypeFilter = AttachableFileTypes.PickerFilter()
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) UseFile(path);
    }

    [RelayCommand]
    private void ClearFile() => CertificateFile = null;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (CalibrationDate is not { } date)
        {
            ValidationMessage = "Enter the calibration date.";
            return;
        }

        if (Instrument.Id is not { } id) return;
        double? factor = null, cost = null, turnaround = null;
        if (!string.IsNullOrWhiteSpace(FactorText))
        {
            if (InstrumentEditorViewModel.TryParseNumber(FactorText, out var f)) factor = f;
            else ValidationMessage = "Enter the calibration factor as a number.";
        }
        if (ValidationMessage is null && !string.IsNullOrWhiteSpace(CostText))
        {
            if (InstrumentEditorViewModel.TryParseNumber(CostText?.TrimStart('$', '€', '£'), out var c)) cost = c;
            else ValidationMessage = "Enter the cost as a number.";
        }

        if (ValidationMessage is null && !string.IsNullOrWhiteSpace(TurnaroundText))
        {
            if (InstrumentEditorViewModel.TryParseNumber(TurnaroundText, out var t) && t == Math.Floor(t)) turnaround = t;
            else ValidationMessage = "Enter the lab turnaround as whole days.";
        }

        double? coverage = null;
        var (uncertainties, uncertaintyProblem) = CalibrationUncertainty.ReadLines(UncertaintyLines);
        ValidationMessage ??= uncertaintyProblem;
        if (ValidationMessage is null && !string.IsNullOrWhiteSpace(CoverageText))
        {
            if (InstrumentEditorViewModel.TryParseNumber(CoverageText, out var k)) coverage = k;
            else ValidationMessage = "Enter the coverage factor k as a number.";
        }

        ValidationMessage ??= QualityFactorsProblem();
        if (ValidationMessage is not null) return;
        var calibration = new InstrumentCalibration
        {
            InstrumentId = id, CalibrationDate = date.Date, CalibrationDue = CalibrationDue?.Date, CalibratedBy = CalibratedBy,
            CertificateNumber = CertificateNumber, Notes = Notes, CalibrationFactor = factor, Cost = cost is { } money ? (decimal)money : null,
            TurnaroundDays = turnaround is { } days ? (int)days : null,
            Uncertainty = new CalibrationUncertainty(uncertainties, CalibrationUncertainty.DefaultCoverage).ToStored(),
            UncertaintyCoverage = uncertainties.Count == 0 ? null : coverage
        };
        InstrumentCalibration? stored = null;
        ValidationMessage = Attempt(() => stored = InstrumentCalibrations.Record(calibration, CertificateFile, MarkReturned && IsAtLab),
            "Could not record the calibration.");
        if (ValidationMessage is not null) return;

        Result = stored;
        if (SaveQualityFactors() is { } factorsFailure) NotifyUser("Record Calibration", factorsFailure, false);
        IsDirty = false;
        _sheet.Close(saved: true);
    }

    [RelayCommand]
    private void Cancel() => _sheet.Close(saved: false);
}
