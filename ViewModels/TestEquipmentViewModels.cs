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
using Microsoft.Data.Sqlite;
using Olympus_2.Controls;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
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

    public TestEquipmentViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<InstrumentEditorView, InstrumentEditorViewModel>();
        Toast = new ToastManager();

        var instrumentNameTemplate = new FuncDataTemplate<TestEquipmentTreeRow>((row, _) =>
        {
            var label = new TextBlock
            {
                Text = row.Name,
                FontSize = row.IsCategoryHeader ? 14 : 13,
                FontWeight = row.IsCategoryHeader ? FontWeight.Bold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var cell = new Border
            {
                Child = label,
                Padding = row.IsCategoryHeader ? new Thickness(8, 5) : new Thickness(0, 2)
            };
            if (row.IsCategoryHeader) cell.Classes.Add("EquipmentTypeHeader");
            return cell;
        });

        Source = new HierarchicalTreeDataGridSource<TestEquipmentTreeRow>(Groups)
        {
            Columns =
            {
                new HierarchicalExpanderColumn<TestEquipmentTreeRow>(
                    new TemplateColumn<TestEquipmentTreeRow>("Instrument", instrumentNameTemplate, null!, null,
                        new TemplateColumnOptions<TestEquipmentTreeRow>
                        {
                            CanUserResizeColumn = true,
                            CanUserSortColumn = true,
                            CompareAscending = (left, right) => string.Compare(left?.Name, right?.Name, StringComparison.CurrentCultureIgnoreCase),
                            CompareDescending = (left, right) => string.Compare(right?.Name, left?.Name, StringComparison.CurrentCultureIgnoreCase)
                        }),
                    row => row.Children),
            }
        }
            .WithTextColumn("Type", row => row.Type, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Make / model", row => row.MakeModel, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Serial number", row => row.SerialNumber, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Source / range", row => row.InventoryDetail, o => { o.CanUserResize = true; o.IsReadOnly = true; })
            .WithTextColumn("Calibrated", row => row.CalibrationDateDisplay, o => { o.CanUserResize = true; o.IsReadOnly = true; })
            .WithTextColumn("Calibration due", row => row.CalibrationDueDisplay, o => { o.CanUserResize = true; o.IsReadOnly = true; });
        Source.Columns.Add(new TemplateColumn<TestEquipmentTreeRow>("Status",
            new FuncDataTemplate<TestEquipmentTreeRow>((row, _) => StatusBadgeCell.Create(row?.StatusText, row?.StatusBadgeClass)), null!, null,
            new TemplateColumnOptions<TestEquipmentTreeRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.StatusText, right?.StatusText, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.StatusText, left?.StatusText, StringComparison.CurrentCultureIgnoreCase)
            }));
        Source.RowSelection!.SelectionChanged += (_, _) => Selected = Source.RowSelection.SelectedItem?.Instrument;

        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoItems));

        CanEdit = HomeViewModel.CanOpenPhysicistApplications;
        Refresh();
    }

    public ObservableCollection<TestInstrument> Items { get; } = new();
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
        BuildGroups();
        if (Selected is { } selected && !Groups.Any(group => group.Children.Any(child => child.Instrument?.Id == selected.Id)))
            Selected = null;
    }

    [RelayCommand]
    private void ClearFilter() => FilterText = string.Empty;

    private bool MatchesFilter(TestInstrument instrument)
    {
        if (!IsFiltering) return true;
        var text = FilterText.Trim();
        return Contains(instrument.Name, text) || Contains(instrument.Category, text) || Contains(instrument.MakeModel, text)
               || Contains(instrument.SerialNumber, text);
    }

    private static bool Contains(string? value, string text) =>
        value is not null && value.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    public ObservableCollection<TestEquipmentTreeRow> Groups { get; } = new();
    public HierarchicalTreeDataGridSource<TestEquipmentTreeRow> Source { get; }

    public bool CanEdit { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedIsRetired), nameof(RetireText))]
    private TestInstrument? _selected;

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
        var selectedId = Selected?.Id;
        Items.Clear();
        try
        {
            foreach (var i in InstrumentManager.GetInstruments(ShowRetired)) Items.Add(i);
            BuildGroups();
        }
        catch (Exception e)
        {
            Notify($"Could not load the test equipment: {e.Message}", success: false);
        }

        var today = DateTime.Today;
        var active = Items.Where(i => !i.IsRetired).ToList();
        var expired = active.Count(i => i.StateOn(today) == CalibrationState.Expired);
        var soon = active.Count(i => i.StateOn(today) == CalibrationState.DueSoon);
        Summary = $"{active.Count} in use · {expired} calibration expired · {soon} due within {TestInstrument.DueSoonDays} days";
        Select(Items.FirstOrDefault(i => i.Id == selectedId));
    }

    private void Select(TestInstrument? instrument)
    {
        Selected = instrument;
        if (instrument is null) return;

        var groupIndex = Groups.ToList().FindIndex(group => group.Children.Any(child => child.Instrument?.Id == instrument.Id));
        if (groupIndex < 0) return;
        var childIndex = Groups[groupIndex].Children.ToList().FindIndex(child => child.Instrument?.Id == instrument.Id);
        Source.Expand(new IndexPath(groupIndex));
        Source.RowSelection!.SelectedIndex = new IndexPath(new[] { groupIndex, childIndex });
    }

    private void BuildGroups()
    {
        Groups.Clear();
        var knownCategories = new HashSet<string>(TestInstrument.Categories, StringComparer.OrdinalIgnoreCase);

        foreach (var category in TestInstrument.Categories)
        {
            AddGroup(category, Items.Where(item => string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase)));
        }

        var otherCategories = Items.Select(item => item.Category?.Trim())
            .Where(category => !string.IsNullOrWhiteSpace(category) && !knownCategories.Contains(category))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(category => category, StringComparer.OrdinalIgnoreCase);
        foreach (var category in otherCategories)
            AddGroup(category!, Items.Where(item => string.Equals(item.Category?.Trim(), category, StringComparison.OrdinalIgnoreCase)));

        AddGroup("Uncategorized", Items.Where(item => string.IsNullOrWhiteSpace(item.Category)));
        Source.ExpandAll();
        OnPropertyChanged(nameof(NoMatches));
    }

    private void AddGroup(string category, IEnumerable<TestInstrument> instruments)
    {
        var items = instruments.Where(MatchesFilter).ToList();
        if (items.Count == 0) return;

        var group = new TestEquipmentTreeRow(category);
        foreach (var instrument in items)
            group.Children.Add(new TestEquipmentTreeRow(instrument.Name, instrument));
        Groups.Add(group);
    }

    [RelayCommand]
    private void Add() => OpenEditor(null);

    [RelayCommand]
    private void Edit()
    {
        if (Selected is { } i) OpenEditor(i);
    }

    private void OpenEditor(TestInstrument? existing)
    {
        if (!CanEdit) return;
        var editor = new InstrumentEditorViewModel(Dialog, existing);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                Refresh();
                Select(Items.FirstOrDefault(i => i.Id == editor.Result?.Id));
                Notify(existing is null ? "Instrument added" : "Instrument saved");
            })
            .Show();
    }

    /// <summary>Retires the selected instrument (or returns a retired one to use).</summary>
    [RelayCommand]
    private void ToggleRetired()
    {
        if (!CanEdit || Selected is not { } instrument) return;
        try
        {
            instrument.IsRetired = !instrument.IsRetired;
            InstrumentManager.Save(instrument);
            Notify(instrument.IsRetired ? $"{instrument.Name} retired" : $"{instrument.Name} is back in use");
            Refresh();
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or ArgumentException)
        {
            instrument.IsRetired = !instrument.IsRetired;
            Notify($"Could not change the instrument: {e.Message}", success: false);
        }
    }

    [RelayCommand]
    private void Delete()
    {
        if (!CanEdit || Selected is not { Id: { } id } instrument) return;
        int uses;
        try
        {
            uses = InstrumentManager.UsageCount(id);
        }
        catch (SqliteException e)
        {
            Notify($"Could not check the instrument: {e.Message}", success: false);
            return;
        }

        if (uses > 0)
        {
            Notify($"{instrument.Name} was used in {uses} recorded test{(uses == 1 ? "" : "s")} or verification{(uses == 1 ? "" : "s")}, so it can't be deleted. Retire it instead.",
                success: false);
            return;
        }

        Dialog.CreateDialog($"Delete \"{instrument.Name}\"?", "It hasn't been used in any recorded test. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    try
                    {
                        InstrumentManager.Delete(id);
                        Selected = null;
                        Refresh();
                        Notify("Instrument deleted");
                    }
                    catch (Exception e)
                    {
                        Notify(e.Message, success: false);
                    }
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void Notify(string message, bool success = true)
    {
        var toast = Toast.CreateToast("Test equipment").WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
    }
}

/// <summary>A display row in the Test Equipment hierarchy: a category group or one instrument.</summary>
public sealed class TestEquipmentTreeRow(string name, TestInstrument? instrument = null)
{
    public string Name { get; } = name;
    public TestInstrument? Instrument { get; } = instrument;
    public bool IsCategoryHeader => Instrument is null;
    public ObservableCollection<TestEquipmentTreeRow> Children { get; } = new();

    public string Type => Instrument is null
        ? string.Empty
        : string.IsNullOrWhiteSpace(Instrument.Category) ? "Uncategorized" : Instrument.Category;
    public string MakeModel => Instrument?.MakeModel ?? string.Empty;
    public string SerialNumber => Instrument?.SerialNumber ?? string.Empty;
    public string InventoryDetail => Instrument?.InventoryDetail ?? string.Empty;
    public string CalibrationDateDisplay => Instrument?.CalibrationDateDisplay ?? string.Empty;
    public string CalibrationDueDisplay => Instrument?.CalibrationDueDisplay ?? string.Empty;
    public string StatusText => Instrument?.StatusText ?? string.Empty;

    /// <summary>The status pill's colour class (a <see cref="StatusBadgeCell"/> constant); null for a category header.</summary>
    public string? StatusBadgeClass
    {
        get
        {
            if (Instrument is not { } instrument) return null;
            if (instrument.IsRetired) return StatusBadgeCell.Neutral;
            return instrument.StateOn(DateTime.Today) switch
            {
                CalibrationState.Expired => StatusBadgeCell.Fail,
                CalibrationState.DueSoon => StatusBadgeCell.Warning,
                CalibrationState.Current => StatusBadgeCell.Pass,
                _ => StatusBadgeCell.Neutral
            };
        }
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
        _activityReferenceDateText = string.Empty;
        _maxReadingText = string.Empty;
        if (existing is null)
        {
            _calibrationDateText = string.Empty;
            _calibrationDueText = string.Empty;
            return;
        }

        _nuclide = existing.Nuclide;
        _activityText = NumberText(existing.Activity);
        _activityUnit = existing.ActivityUnit ?? ActivityUnits.MicroCurie;
        _activityReferenceDateText = DateText(existing.ActivityReferenceDate);
        _maxReadingText = NumberText(existing.MaxReading);
        _readingUnit = existing.ReadingUnit ?? ReadingUnits.MicroSievertPerHour;

        _name = existing.Name;
        _category = existing.Category;
        _make = existing.Make;
        _model = existing.Model;
        _serialNumber = existing.SerialNumber;
        _calibrationDateText = DateText(existing.CalibrationDate);
        _calibrationDueText = DateText(existing.CalibrationDue);
        _calibratedBy = existing.CalibratedBy;
        _certificateNumber = existing.CertificateNumber;
        _notes = existing.Notes;
    }

    /// <summary>The add/edit check-source dialog: the category is fixed to Check source.</summary>
    public static InstrumentEditorViewModel ForCheckSource(DialogManager dialog, TestInstrument? existing)
    {
        var vm = new InstrumentEditorViewModel(dialog, existing) { IsCheckSourceDialog = true };
        vm.Category = TestInstrument.CheckSourceCategory;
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

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ActivityTodayDisplay))]
    private string _activityReferenceDateText;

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
            if (!ParseDate(ActivityReferenceDateText, out var reference)) return "Enter the reference date as yyyy-mm-dd.";
            var probe = new TestInstrument { Nuclide = Nuclide, Activity = activity, ActivityUnit = ActivityUnit, ActivityReferenceDate = reference };
            if (reference is null) return "Enter the reference date to correct for decay.";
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
    [ObservableProperty] private string _calibrationDateText;
    [ObservableProperty] private string _calibrationDueText;
    [ObservableProperty] private string? _calibratedBy;
    [ObservableProperty] private string? _certificateNumber;
    [ObservableProperty] private string? _notes;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>Fills the due date one year after the calibration date (the usual cycle) when it is empty.</summary>
    partial void OnCalibrationDateTextChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(CalibrationDueText) && ParseDate(value, out var done) && done is { } d)
            CalibrationDueText = DateText(d.AddYears(1));
    }

    public TestInstrument? Result { get; private set; }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;   // a message from an earlier attempt no longer applies
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationMessage = "Required: Name";
            return;
        }

        if (!ParseDate(CalibrationDateText, out var calibrated))
        {
            ValidationMessage = "Enter the calibration date as yyyy-mm-dd (or leave it empty).";
            return;
        }

        if (!ParseDate(CalibrationDueText, out var due))
        {
            ValidationMessage = "Enter the calibration due date as yyyy-mm-dd (or leave it empty).";
            return;
        }

        double? activity = null, maxReading = null;
        DateTime? activityReference = null;
        if (IsCheckSource)
        {
            if (!string.IsNullOrWhiteSpace(ActivityText))
            {
                if (!TryParseNumber(ActivityText, out var a) || a is not > 0)
                {
                    ValidationMessage = "Enter the activity as a number greater than zero (or leave it empty).";
                    return;
                }

                activity = a;
            }

            if (!ParseDate(ActivityReferenceDateText, out activityReference))
            {
                ValidationMessage = "Enter the activity reference date as yyyy-mm-dd (or leave it empty).";
                return;
            }
        }

        if (ShowMeterFields && !string.IsNullOrWhiteSpace(MaxReadingText))
        {
            if (!TryParseNumber(MaxReadingText, out var m) || m is not > 0)
            {
                ValidationMessage = "Enter the maximum reading as a number greater than zero (or leave it empty).";
                return;
            }

            maxReading = m;
        }

        var instrument = _existing ?? new TestInstrument();
        instrument.Name = Name.Trim();
        instrument.Category = Clean(Category);
        instrument.Make = Clean(Make);
        instrument.Model = Clean(Model);
        instrument.SerialNumber = Clean(SerialNumber);
        instrument.CalibrationDate = calibrated;
        instrument.CalibrationDue = due;
        instrument.CalibratedBy = Clean(CalibratedBy);
        instrument.CertificateNumber = Clean(CertificateNumber);
        instrument.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes;
        // Check-source and meter fields are kept only for those categories.
        instrument.Nuclide = IsCheckSource ? Clean(Nuclide) : null;
        instrument.Activity = activity;
        instrument.ActivityUnit = activity is null ? null : ActivityUnit;
        instrument.ActivityReferenceDate = IsCheckSource ? activityReference : null;
        instrument.MaxReading = maxReading;
        instrument.ReadingUnit = maxReading is null ? null : ReadingUnit;

        try
        {
            InstrumentManager.Save(instrument);
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or ArgumentException)
        {
            ValidationMessage = $"Could not save the instrument: {e.Message}";
            return;
        }

        Result = instrument;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string DateText(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;

    private static string NumberText(double? d) => d?.ToString("0.######", CultureInfo.CurrentCulture) ?? string.Empty;

    /// <summary>A number in the current culture (or invariant, with a point).</summary>
    internal static bool TryParseNumber(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>Empty is fine (no date); otherwise yyyy-mm-dd or a date in the current culture.</summary>
    internal static bool ParseDate(string? text, out DateTime? date)
    {
        date = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ||
            DateTime.TryParse(text.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.None, out d))
        {
            date = d.Date;
            return true;
        }

        return false;
    }
}
