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
/// Test Equipment (physicist applications): the meters, chambers and phantoms used for testing, with their
/// calibration. The testing dialog records which were used; one whose calibration has expired can't be used
/// to complete a test, and the Dashboard lists calibrations that are due.
/// </summary>
public partial class TestEquipmentViewModel : PageViewModel
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    public TestEquipmentViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<InstrumentKitsView, InstrumentKitsViewModel>();
        Dialog.Register<InstrumentBookingView, InstrumentBookingViewModel>();
        Dialog.Register<ConstancyReadingView, ConstancyReadingViewModel>();
        Toast = new ToastManager();

        // Grouped by instrument category; the instrument's name is each row's own text. Make / model, source / range
        // and the calibration date are in the detail pane beside the list. The serial number is sized to its content so
        // it is never cut off; Type takes the width left over and trims first.
        Source = GridColumns.Grouped(Groups, "Instrument")
            .WithItemTrimmedText<TestInstrument>("Type", i => TypeText(i), TrimmedGridColumns.Share())
            .WithItemText<TestInstrument, string>("Serial number", i => i.SerialNumber ?? string.Empty)
            .WithItemText<TestInstrument, string>("Calibration due", i => i.CalibrationDueDisplay)
            // Who has it now and its next booking (InstrumentBookings; TestEquipmentViewModel.Bookings.cs).
            .WithItemText<TestInstrument, string>("With", i => WithText(i))
            .WithItemText<TestInstrument, string>("Booked", i => BookedText(i))
            // The chip gets a width of its own so "Calibration expires soon" is never cut off at the right edge.
            .WithItemTemplate<TestInstrument>("Status", StatusCell, i => i.StatusText,
                TrimmedGridColumns.StatusChipWidth);
        Source.RowSelection!.SelectionChanged += (_, _) => Selected = Source.RowSelection?.SelectedItem?.Item;

        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoItems));

        CanEdit = HomeViewModel.CanOpenPhysicistApplications;
        Refresh();
    }

    public BulkObservableCollection<TestInstrument> Items { get; } = new();
    public bool HasNoItems => Items.Count == 0;

    /// <summary>Case-insensitive "contains" match on an instrument's name, type, make/model and serial number.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltering), nameof(NoMatches))]
    private string _filterText = string.Empty;

    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    /// <summary>Filtering, instruments are loaded, and none match.</summary>
    public bool NoMatches => IsFiltering && Items.Count > 0 && Groups.Count == 0;

    partial void OnFilterTextChanged(string value)
    {
        var selected = Selected;
        BuildGroups();
        if (selected is null) return;
        // Rebuilding the rows clears the grid's selection: put it back when the instrument still matches.
        if (GroupedRows.Items(Groups).Any(i => i.Id == selected.Id)) Select(selected);
        else Selected = null;
    }

    [RelayCommand]
    private void ClearFilter() => FilterText = string.Empty;

    private bool MatchesFilter(TestInstrument instrument)
    {
        if (!IsFiltering) return true;
        var text = FilterText.Trim();
        return instrument.Name.ContainsText(text, StringComparison.CurrentCultureIgnoreCase) || instrument.Category.ContainsText(text, StringComparison.CurrentCultureIgnoreCase) || instrument.MakeModel.ContainsText(text, StringComparison.CurrentCultureIgnoreCase)
               || instrument.SerialNumber.ContainsText(text, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>The rows of the grid: the instruments that match the filter, grouped by category.</summary>
    public BulkObservableCollection<GroupRow<TestInstrument>> Groups { get; } = new();
    public HierarchicalTreeDataGridSource<GroupRow<TestInstrument>> Source { get; }

    /// <summary>The status pill's colour class (a <see cref="StatusBadgeCell"/> constant) for an instrument.</summary>
    public static string StatusBadgeClass(TestInstrument instrument)
    {
        if (instrument.IsRetired) return StatusBadgeCell.Neutral;
        return instrument.StateOn(DateTime.Today) switch
        {
            CalibrationState.Expired => StatusBadgeCell.Fail,
            CalibrationState.DueSoon => StatusBadgeCell.Warning,
            CalibrationState.Current => StatusBadgeCell.Pass,
            _ => StatusBadgeCell.Neutral
        };
    }

    public bool CanEdit { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedIsRetired), nameof(RetireText), nameof(SelectedHeading),
        nameof(SelectedType), nameof(SelectedStatusChip))]
    private TestInstrument? _selected;

    /// <summary>An instrument's category, or "Uncategorized".</summary>
    public static string TypeText(TestInstrument i) => string.IsNullOrWhiteSpace(i.Category) ? "Uncategorized" : i.Category;

    /// <summary>The detail pane's title: the selected instrument's name.</summary>
    public string SelectedHeading => Selected?.Name ?? "Instrument";

    public string SelectedType => Selected is { } i ? TypeText(i) : string.Empty;

    /// <summary>The selected instrument's status chip (icon and words, same as the list's Status column).</summary>
    public Control? SelectedStatusChip => Selected is { } i ? StatusBadgeCell.Create(i.StatusText, StatusBadgeClass(i)) : null;

    public bool HasSelected => Selected is not null;
    public bool SelectedIsRetired => Selected?.IsRetired == true;
    public string RetireText => SelectedIsRetired ? "Return to Use" : "Retire";

    /// <summary>Also list instruments no longer in use.</summary>
    [ObservableProperty] private bool _showRetired;

    partial void OnShowRetiredChanged(bool value) => Refresh();

    [ObservableProperty] private string _summary = string.Empty;

    [RelayCommand]
    public void Refresh()
    {
        var showRetired = ShowRetired;
        _ = Loading.Run("the test equipment",
            () => (Instruments: InstrumentManager.GetInstruments(showRetired), Bookings: InstrumentBookings.GetActive(DateTime.Today),
                Pending: PendingSync.Load()), data =>
        {
            PendingSync.Use(data.Pending);
            // A scanned label's instrument (Reveal) is selected; a retired one first needs Show retired, which loads again.
            if (_revealId is { } reveal && data.Instruments.All(i => i.Id != reveal) && !ShowRetired)
            {
                ShowRetired = true;
                return;
            }

            var selectedId = _revealId ?? Selected?.Id;   // read here, not captured: Retry runs this again later
            _revealId = null;
            _bookings = data.Bookings;
            Items.ReplaceAll(PendingDeletes.Current.Visible(data.Instruments, "TestInstruments", i => i.Id));   // hidden while Undo is offered
            BuildGroups();

            var today = DateTime.Today;
            var active = Items.Where(i => !i.IsRetired).ToList();
            var expired = active.Count(i => i.StateOn(today) == CalibrationState.Expired);
            var soon = active.Count(i => i.StateOn(today) == CalibrationState.DueSoon);
            Summary = $"{active.Count} in use · {expired} calibration expired · {soon} due within {TestInstrument.DueSoonDays} days";
            Select(Items.FirstOrDefault(i => i.Id == selectedId));
        });
    }

    private void Select(TestInstrument? instrument)
    {
        Selected = instrument;
        if (instrument is null) return;
        GroupedRows.Select(Source, Groups, i => i.Id == instrument.Id);
        Selected ??= instrument;
    }

    private void BuildGroups()
    {
        Groups.ReplaceAll(GroupedRows.Build(Items.Where(MatchesFilter).ToList(), i => i.Name, i => i.Category, order: TestInstrument.Categories));
        Source.ExpandAll();
        OnPropertyChanged(nameof(NoMatches));
    }

    [RelayCommand]
    private void Add() => OpenEditor(null);

    [RelayCommand]
    private void Edit()
    {
        if (Selected is { } i) OpenEditor(i);
    }

    /// <summary>The instrument editor, in the side sheet that takes the detail pane's place while it is open.</summary>
    public SideSheetState<InstrumentEditorViewModel> Sheet { get; } = new();

    private void OpenEditor(TestInstrument? existing)
    {
        if (!CanEdit) return;
        if (Sheet.Editor is { } open)
        {
            if (existing is not null && open.Existing?.Id == existing.Id) return;   // already open
            if (open.IsDirty)
            {
                NotifyUser("Test equipment", "Save or cancel the instrument you are editing first.", success: false);
                return;
            }
        }

        var editor = new InstrumentEditorViewModel(Dialog, existing) { Sheet = Sheet };
        Sheet.Open(editor, (closed, saved) =>
        {
            if (!saved) return;
            Refresh();
            Select(Items.FirstOrDefault(i => i.Id == closed.Result?.Id));
            NotifyUser("Test equipment", existing is null ? "Instrument added" : "Instrument saved");
        });
    }

    /// <summary>Delete in the side sheet's ⋯ menu: the instrument being edited (not the row selected meanwhile).</summary>
    [RelayCommand]
    private void DeleteEdited()
    {
        if (Sheet.Editor?.Existing is { } instrument) DeleteInstrument(instrument);
    }

    /// <summary>Retires the selected instrument (or returns a retired one to use).</summary>
    [RelayCommand]
    private void ToggleRetired()
    {
        if (!CanEdit || Selected is not { } instrument) return;
        instrument.IsRetired = !instrument.IsRetired;
        if (!Try("Test equipment", () => InstrumentManager.Save(instrument), failure: "Could not change the instrument."))
        {
            instrument.IsRetired = !instrument.IsRetired;
            return;
        }

        NotifyUser("Test equipment", instrument.IsRetired ? $"{instrument.Name} retired" : $"{instrument.Name} is back in use");
        Refresh();
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is { } instrument) DeleteInstrument(instrument);
    }

    private void DeleteInstrument(TestInstrument instrument)
    {
        if (!CanEdit || instrument.Id is not { } id) return;
        var uses = 0;
        if (!Try("Test equipment", () => uses = InstrumentManager.UsageCount(id), failure: "Could not check the instrument.")) return;

        if (uses > 0)
        {
            NotifyUser("Test equipment",
                $"{instrument.Name} was used in {uses.Plural("recorded test")} or {uses.PluralWord("verification")}, so it can't be deleted. Retire it instead.",
                success: false);
            return;
        }

        Dialog.CreateDialog($"Delete \"{instrument.Name}\"?", "It hasn't been used in any recorded test. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (Sheet.Editor?.Existing?.Id == id) Sheet.Close(saved: false);
                    Selected = null;
                    DeleteWithUndo("Test equipment", "TestInstruments", id, $"\"{instrument.Name}\"",
                        () => InstrumentManager.Delete(id), Refresh, "Could not delete the instrument.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}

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
