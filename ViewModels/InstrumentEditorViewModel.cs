using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Adds or edits a test instrument and its calibration. Check sources also record nuclide, activity and reference
/// date (with the decay-corrected activity shown live); meters their maximum reading. <see cref="ForCheckSource"/>
/// opens it as the add/edit check-source dialog (category fixed), e.g. from a shielding verification.
/// </summary>
public partial class InstrumentEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly TestInstrument? _existing;

    public InstrumentEditorViewModel(DialogManager dialog, TestInstrument? existing)
    {
        _dialog = dialog;
        _existing = existing;
        _activityText = string.Empty;
        _maxReadingText = string.Empty;
        if (existing is null) return;

        _nuclide = existing.Nuclide;
        _activityText = NumberText(existing.Activity);
        _activityUnit = existing.ActivityUnit ?? ActivityUnits.MicroCurie;
        _activityReferenceDate = existing.ActivityReferenceDate?.Date;
        _maxReadingText = NumberText(existing.MaxReading);
        _readingUnit = existing.ReadingUnit ?? ReadingUnits.MicroSievertPerHour;

        _name = existing.Name;
        _category = existing.Category;
        _make = existing.Make;
        _model = existing.Model;
        _serialNumber = existing.SerialNumber;
        _calibrationDate = existing.CalibrationDate?.Date;
        _calibrationDue = existing.CalibrationDue?.Date;
        _calibratedBy = existing.CalibratedBy;
        _certificateNumber = existing.CertificateNumber;
        _notes = existing.Notes;
    }

    /// <summary>The add/edit check-source dialog: the category is fixed to Check source.</summary>
    public static InstrumentEditorViewModel ForCheckSource(DialogManager dialog, TestInstrument? existing)
    {
        var vm = new InstrumentEditorViewModel(dialog, existing) { IsCheckSourceDialog = true };
        vm.Category = TestInstrument.CheckSourceCategory;
        vm.IsDirty = false;   // the fixed category is not a change
        return vm;
    }

    public bool IsNew => _existing is null;

    /// <summary>Opened as the check-source dialog (category fixed).</summary>
    public bool IsCheckSourceDialog { get; private init; }

    public bool CanChooseCategory => !IsCheckSourceDialog;

    public string DialogTitle => IsCheckSourceDialog
        ? IsNew ? "Add Check Source" : "Edit Check Source"
        : IsNew ? "Add Test Equipment" : "Edit Test Equipment";

    public string SaveText => IsCheckSourceDialog ? IsNew ? "Add Check Source" : "Save Changes" : IsNew ? "Add Instrument" : "Save Changes";
    public IReadOnlyList<string> Categories => TestInstrument.Categories;
    public IReadOnlyList<string> NuclideOptions => RadionuclideDataService.Names;
    public IReadOnlyList<string> ActivityUnitOptions => ActivityUnits.All;
    public IReadOnlyList<string> ReadingUnitOptions => ReadingUnits.RateUnits;

    [ObservableProperty] private string? _name;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCheckSource), nameof(ShowMeterFields))]
    private string? _category;

    /// <summary>Show the check-source fields (nuclide, activity, reference date).</summary>
    public bool IsCheckSource => Category == TestInstrument.CheckSourceCategory;

    /// <summary>Show the maximum reading (meters only).</summary>
    public bool ShowMeterFields => Category is { } c && TestInstrument.ReadingCategories.Contains(c);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ActivityTodayDisplay))]
    private string? _nuclide;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ActivityTodayDisplay))]
    private string _activityText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ActivityTodayDisplay))]
    private string? _activityUnit = ActivityUnits.MicroCurie;

    /// <summary>The certificate's reference date for the activity (optional).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ActivityTodayDisplay))]
    private DateTime? _activityReferenceDate;

    [ObservableProperty] private string _maxReadingText;
    [ObservableProperty] private string? _readingUnit = ReadingUnits.MicroSievertPerHour;

    /// <summary>The day the decay-corrected activity is shown for (today; settable for tests).</summary>
    public DateTime Today { get; set; } = DateTime.Today;

    /// <summary>"Activity today: 9.62 µCi (0.356 MBq)", or what is missing.</summary>
    public string ActivityTodayDisplay
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ActivityText)) return "Enter the activity from the source certificate.";
            if (!TryParseNumber(ActivityText, out var activity) || activity is not > 0) return "Enter the activity as a number.";
            var reference = ActivityReferenceDate?.Date;
            var probe = new TestInstrument { Nuclide = Nuclide, Activity = activity, ActivityUnit = ActivityUnit, ActivityReferenceDate = reference };
            if (reference is null) return "Enter the reference date to correct for decay.";
            if (RadionuclideDataService.BlockedMessage is { } blocked) return blocked;
            if (RadionuclideDataService.Get(Nuclide) is null)
                return string.IsNullOrWhiteSpace(Nuclide) ? "Choose the nuclide to correct for decay." : $"There is no half-life for {Nuclide}.";
            var now = probe.ActivityOn(Today)!.Value;
            var mbq = probe.ActivityMBqOn(Today);
            var text = "Activity today: " + TestInstrument.FormatActivity(now, ActivityUnit);
            if (mbq is { } m && ActivityUnit != ActivityUnits.MegaBecquerel) text += $" ({TestInstrument.FormatActivity(m, ActivityUnits.MegaBecquerel)})";
            return text;
        }
    }

    [ObservableProperty] private string? _make;
    [ObservableProperty] private string? _model;
    [ObservableProperty] private string? _serialNumber;
    [ObservableProperty] private DateTime? _calibrationDate;
    [ObservableProperty] private DateTime? _calibrationDue;
    [ObservableProperty] private string? _calibratedBy;
    [ObservableProperty] private string? _certificateNumber;
    [ObservableProperty] private string? _notes;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    // The dates have none: the date fields take only dates, and all three are optional.
    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _activityError;
    [ObservableProperty] private string? _maxReadingError;

    partial void OnNameChanged(string? value) => NameError = null;
    partial void OnActivityTextChanged(string value) => ActivityError = null;
    partial void OnMaxReadingTextChanged(string value) => MaxReadingError = null;

    /// <summary>Fills the due date one year after the calibration date (the usual cycle) when it is empty.</summary>
    partial void OnCalibrationDateChanged(DateTime? value)
    {
        if (CalibrationDue is null && value is { } d)
            CalibrationDue = d.Date.AddYears(1);
    }

    public TestInstrument? Result { get; private set; }

    [RelayCommand]
    private void Save()
    {
        // A message from an earlier attempt no longer applies.
        ValidationMessage = NameError = ActivityError = MaxReadingError = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationMessage = NameError = "Required: Name";
            return;
        }

        var calibrated = CalibrationDate?.Date;
        var due = CalibrationDue?.Date;
        double? activity = null, maxReading = null;
        DateTime? activityReference = null;
        if (IsCheckSource)
        {
            if (!string.IsNullOrWhiteSpace(ActivityText))
            {
                if (!TryParseNumber(ActivityText, out var a) || a is not > 0)
                {
                    ValidationMessage = ActivityError = "Enter the activity as a number greater than zero (or leave it empty).";
                    return;
                }

                activity = a;
            }

            activityReference = ActivityReferenceDate?.Date;
        }

        if (ShowMeterFields && !string.IsNullOrWhiteSpace(MaxReadingText))
        {
            if (!TryParseNumber(MaxReadingText, out var m) || m is not > 0)
            {
                ValidationMessage = MaxReadingError = "Enter the maximum reading as a number greater than zero (or leave it empty).";
                return;
            }

            maxReading = m;
        }

        // Work on a copy: the instrument in the list changes only after the save succeeded.
        var instrument = _existing?.Clone() ?? new TestInstrument();
        instrument.Name = Name.Trim();
        instrument.Category = Category.NullIfBlank();
        instrument.Make = Make.NullIfBlank();
        instrument.Model = Model.NullIfBlank();
        instrument.SerialNumber = SerialNumber.NullIfBlank();
        instrument.CalibrationDate = calibrated;
        instrument.CalibrationDue = due;
        instrument.CalibratedBy = CalibratedBy.NullIfBlank();
        instrument.CertificateNumber = CertificateNumber.NullIfBlank();
        instrument.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes;
        // Check-source and meter fields are kept only for those categories.
        instrument.Nuclide = IsCheckSource ? Nuclide.NullIfBlank() : null;
        instrument.Activity = activity;
        instrument.ActivityUnit = activity is null ? null : ActivityUnit;
        instrument.ActivityReferenceDate = IsCheckSource ? activityReference : null;
        instrument.MaxReading = maxReading;
        instrument.ReadingUnit = maxReading is null ? null : ReadingUnit;

        ValidationMessage = Attempt(() => InstrumentManager.Save(instrument), "Could not save the instrument.");
        if (ValidationMessage is not null) return;

        _existing?.CopyFrom(instrument);
        Result = _existing ?? instrument;
        IsDirty = false;
        if (Sheet is { } sheet) sheet.Close(saved: true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (Sheet is { } sheet) sheet.Close(saved: false);
        else _dialog.Close(this);
    }

    /// <summary>Set when the editor is shown in the page's side sheet (Test Equipment) instead of as a dialog.</summary>
    public SideSheetState<InstrumentEditorViewModel>? Sheet { get; init; }

    /// <summary>The instrument being edited; null for a new one.</summary>
    public TestInstrument? Existing => _existing;

    /// <summary>A field changed since the editor opened: closing the side sheet asks first.</summary>
    [ObservableProperty] private bool _isDirty;

    private static readonly HashSet<string> EditableFields =
    [
        nameof(Name), nameof(Category), nameof(Make), nameof(Model), nameof(SerialNumber), nameof(CalibrationDate),
        nameof(CalibrationDue), nameof(CalibratedBy), nameof(CertificateNumber), nameof(Notes), nameof(Nuclide),
        nameof(ActivityText), nameof(ActivityUnit), nameof(ActivityReferenceDate), nameof(MaxReadingText), nameof(ReadingUnit)
    ];

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && EditableFields.Contains(name)) IsDirty = true;
    }

    private static string NumberText(double? d) => d?.ToString("0.######", CultureInfo.CurrentCulture) ?? string.Empty;

    /// <summary>A number in the current culture (or invariant, with a point).</summary>
    internal static bool TryParseNumber(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
