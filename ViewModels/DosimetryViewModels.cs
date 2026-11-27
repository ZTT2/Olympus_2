using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Dosimetry (physicist applications): patient dose estimates for radiography, fluoroscopy, CT and fetal dose,
/// filed by site. Each report names the patient (MRN) and the unit(s) used; the site is the main filter.
/// </summary>
public partial class DosimetryViewModel : PageViewModel
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    private Dictionary<int, Units> _units = new();

    public DosimetryViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<DoseReportEditorView, DoseReportEditorViewModel>();
        Toast = new ToastManager();
        // Grouped by exam type; the exam date is each row's own text.
        Source = GridColumns.Grouped(Groups, "Exam type / exam date")
            .WithItemText<DoseReportDisplay, string>("MRN", r => r.Report.PatientMrn)
            .WithItemTrimmedText<DoseReportDisplay>("Patient", r => r.Report.PatientName, TrimmedGridColumns.Share())
            .WithItemTrimmedText<DoseReportDisplay>("Result", r => r.ResultSummary, TrimmedGridColumns.Share(2))
            .WithItemTrimmedText<DoseReportDisplay>("Physicist", r => r.Report.Physicist, TrimmedGridColumns.Share());
        Source.RowSelection!.SelectionChanged += (_, _) => Selected = Source.RowSelection?.SelectedItem?.Item;
        Items.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasNoItems));
            OnPropertyChanged(nameof(NoMatches));
        };

        _ = Loading.Run("the sites",
            () => EquipmentManager.GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            sites =>
            {
                var keep = SelectedSite?.SiteID;   // read here, not captured: Retry runs this again later
                Sites.ReplaceAll(sites);
                SelectedSite = Sites.FirstOrDefault(s => s.SiteID == keep) ?? Sites.FirstOrDefault();
            });
    }

    public BulkObservableCollection<Sites> Sites { get; } = new();
    public BulkObservableCollection<DoseReportDisplay> Items { get; } = new();

    /// <summary>The rows of the grid: the reports that match the filter, grouped by exam type.</summary>
    public BulkObservableCollection<GroupRow<DoseReportDisplay>> Groups { get; } = new();

    public HierarchicalTreeDataGridSource<GroupRow<DoseReportDisplay>> Source { get; }

    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSite), nameof(HasNoItems), nameof(NoMatches))]
    private Sites? _selectedSite;

    public bool HasSite => SelectedSite is not null;

    /// <summary>A site is chosen but has no dosimetry reports (the empty state over the list).</summary>
    public bool HasNoItems => HasSite && Items.Count == 0;

    /// <summary>The site has reports but the filter hides all of them.</summary>
    public bool NoMatches
    {
        get
        {
            var f = FilterText?.Trim();
            return HasSite && Items.Count > 0 && !string.IsNullOrEmpty(f) && !Items.Any(r => Matches(r, f));
        }
    }

    /// <summary>The filter box holds text.</summary>
    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    partial void OnSelectedSiteChanged(Sites? value) => Refresh();

    /// <summary>Narrows the site's reports by MRN, patient name or exam type.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering), nameof(NoMatches))]
    private string? _filterText;

    [RelayCommand]
    private void ClearFilter() => FilterText = string.Empty;

    partial void OnFilterTextChanged(string? value) => ApplyFilter();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedHeading))]
    private DoseReportDisplay? _selected;

    public bool HasSelected => Selected is not null;

    /// <summary>The detail pane's title: the selected report's patient (or MRN when the name is blank).</summary>
    public string SelectedHeading => Selected?.Report is not { } r ? "Report"
        : string.IsNullOrWhiteSpace(r.PatientName) ? $"MRN {r.PatientMrn}" : r.PatientName;

    /// <summary>How many reports the list shows after the filter ("4 shown"); empty until a site's reports load.</summary>
    [ObservableProperty] private string _shownText = string.Empty;

    [ObservableProperty] private string _summary = string.Empty;

    [RelayCommand]
    public void Refresh()
    {
        var site = SelectedSite;
        if (site?.SiteID != _reportsSiteId)
        {
            // Another site (or none): its reports must never stay on screen under the new one.
            _reportsSiteId = site?.SiteID;
            ReportsLoaded = false;
            _units = new Dictionary<int, Units>();
            Items.Clear();
            Groups.Clear();
            Summary = string.Empty;
            ShownText = string.Empty;
            Selected = null;
        }

        if (site?.SiteID is not { } siteId)
        {
            Loading.Forget("the dose reports");
            Summary = "Choose a site";
            return;
        }

        var siteName = site.Name;
        _ = Loading.Run("the dose reports", () =>
        {
            var units = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId && u.id is not null).ToDictionary(u => u.id!.Value);
            return (Units: units, Reports: DoseReports.ForSites(new[] { siteId }));
        }, loaded =>
        {
            var keep = Selected?.Report.Id;   // read here, not captured: Retry runs this again later
            _units = loaded.Units;
            Items.ReplaceAll(loaded.Reports.Select(r =>
                new DoseReportDisplay(r, siteName, r.UnitIds.Where(loaded.Units.ContainsKey).Select(id => loaded.Units[id]).ToList())));
            ReportsLoaded = true;
            Summary = Items.Count switch { 0 => "0 reports", 1 => "1 report", var n => $"{n} reports" };
            ApplyFilter();
            Select(Items.FirstOrDefault(i => i.Report.Id == keep));
        });
    }

    // The site the reports were last loaded for, and whether that load has worked. A new report is not offered while
    // the site's units failed to load with its reports: the editor would show a site with no units.
    private int? _reportsSiteId;
    private bool _reportsLoaded;

    private bool ReportsLoaded
    {
        get => _reportsLoaded;
        set
        {
            _reportsLoaded = value;
            NewCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>A report can be added once a site is chosen and its reports and units have loaded.</summary>
    private bool CanNew => CanEdit && SelectedSite is not null && _reportsLoaded;

    private void ApplyFilter()
    {
        var f = FilterText?.Trim();
        var keep = Selected?.Report.Id;
        var shown = string.IsNullOrEmpty(f) ? Items.ToList() : Items.Where(r => Matches(r, f)).ToList();
        Groups.ReplaceAll(GroupedRows.Build(shown, r => r.ExamDateText, r => r.Report.ExamType, order: DoseReport.ExamTypes));
        ShownText = HasSite && _reportsLoaded ? $"{shown.Count} shown" : string.Empty;
        Source.ExpandAll();
        Selected = null;
        if (keep is not null) GroupedRows.Select(Source, Groups, r => r.Report.Id == keep);
        OnPropertyChanged(nameof(NoMatches));
    }

    private static bool Matches(DoseReportDisplay r, string f) =>
        r.Report.PatientMrn.Contains(f, StringComparison.OrdinalIgnoreCase) ||
        (r.Report.PatientName?.Contains(f, StringComparison.OrdinalIgnoreCase) ?? false) ||
        r.Report.ExamType.Contains(f, StringComparison.OrdinalIgnoreCase);

    private void Select(DoseReportDisplay? item)
    {
        Selected = item;
        if (item is null) return;
        GroupedRows.Select(Source, Groups, r => ReferenceEquals(r, item));
        Selected ??= item;
    }

    [RelayCommand(CanExecute = nameof(CanNew))]
    private void New()
    {
        if (!CanNew) return;
        Open(null);
    }

    [RelayCommand]
    private void Edit()
    {
        if (CanEdit && Selected is { } s) Open(s.Report);
    }

    private void Open(DoseReport? existing)
    {
        var editor = new DoseReportEditorViewModel(Dialog, SelectedSite!, _units.Values.ToList(), existing);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                Refresh();
                Select(Items.FirstOrDefault(i => i.Report.Id == editor.SavedId));
                NotifyUser("Dosimetry", existing is null ? "Report added" : "Report saved");
            })
            .Show();
    }

    [RelayCommand]
    private void Delete()
    {
        if (!CanEdit || Selected?.Report.Id is not { } id) return;
        Dialog.CreateDialog("Delete this dose report?", $"{Selected.Title} for {Selected.PatientText}. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (!Try("Dosimetry", () => DoseReports.Delete(id), "Report deleted", "Could not delete the report.")) return;
                    Refresh();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        if (Selected is not { } d) return;
        await ExportDoseReport(anchor, d, m => NotifyUser("Dosimetry", m, !m.StartsWith("Could", StringComparison.Ordinal)));
    }

    internal static async Task ExportDoseReport(Control? anchor, DoseReportDisplay d, Action<string> notify)
    {
        try
        {
            var saved = await ExportService.SaveAsync(anchor, "Export dose report", DoseReportService.DefaultFileName(d), ExportService.PdfFile,
                () => Task.Run(() =>
                {
                    d.Letterhead = PracticeBrandManager.LoadLetterhead();
                    return DoseReportService.GeneratePdf(d);
                }));
            if (saved is not null) notify($"Report saved to {saved}");
        }
        catch (Exception e)
        {
            LogService.Error("Could not export the dose report", e);
            notify($"Could not export the report: {e.Message}");
        }
    }
}

/// <summary>One value of a dose worksheet in the editor.</summary>
public partial class DoseFieldViewModel : ObservableObject
{
    private readonly Action _changed;

    public DoseFieldViewModel(DoseField field, string? value, Action changed)
    {
        Field = field;
        _value = value;
        _changed = changed;
    }

    public DoseField Field { get; }
    public string Label => Field.Optional ? Field.Label : Field.Label + " *";
    public string Unit => Field.Unit;
    public string? Hint => Field.Hint;
    public bool HasHint => !string.IsNullOrWhiteSpace(Field.Hint);

    [ObservableProperty] private string? _value;

    partial void OnValueChanged(string? value) => _changed();
}

/// <summary>A unit at the site that can be ticked as used for the exam.</summary>
public partial class DoseUnitChoice : ObservableObject
{
    public DoseUnitChoice(Units unit, bool selected)
    {
        Unit = unit;
        _isSelected = selected;
    }

    public Units Unit { get; }
    public string Label => $"{ExportService.UnitLabel(Unit)} · {Unit.Modality}";
    public string Detail => string.Join(" · ", new[] { Unit.SerialNumber is { Length: > 0 } sn ? $"S/N {sn}" : null, Unit.Room is { Length: > 0 } r ? $"Room {r}" : null }
        .Where(x => x is not null));

    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// Adds or edits a dosimetry report: the patient, the exam, the units used, and a worksheet that calculates the dose
/// as values are typed. Changing the exam type or method keeps any value whose field is still on the worksheet.
/// </summary>
public partial class DoseReportEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly DoseReport? _existing;
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

    public DoseReportEditorViewModel(DialogManager dialog, Sites site, IReadOnlyList<Units> siteUnits, DoseReport? existing)
    {
        _dialog = dialog;
        _existing = existing;
        Site = site;
        _patientMrn = existing?.PatientMrn;
        _patientName = existing?.PatientName;
        _patientDob = existing?.PatientDob?.Date;
        _examDate = (existing?.ExamDate ?? DateTime.Today).Date;
        _physicist = existing?.Physicist ?? GlobalConfig.currentUser?.DisplayName;
        _notes = existing?.Notes;
        if (existing is not null)
            foreach (var (k, v) in existing.Inputs) _values[k] = v;
        foreach (var u in siteUnits.OrderBy(u => u.Modality).ThenBy(u => u.Room))
            Units.Add(new DoseUnitChoice(u, existing?.UnitIds.Contains(u.id ?? -1) == true));
        _examType = existing?.ExamType ?? DoseReport.Radiography;
        _method = existing?.Method ?? DoseWorksheet.MethodsFor(_examType).FirstOrDefault();
        BuildFields();
    }

    public Sites Site { get; }
    public string DialogTitle => _existing is null ? $"New Dose Report · {Site.Name}" : $"Edit Dose Report · {Site.Name}";
    public IReadOnlyList<string> ExamTypes => DoseReport.ExamTypes;
    public ObservableCollection<DoseUnitChoice> Units { get; } = new();
    public bool HasNoUnits => Units.Count == 0;

    [ObservableProperty] private string? _patientMrn;
    [ObservableProperty] private string? _patientName;
    [ObservableProperty] private DateTime? _patientDob;
    [ObservableProperty] private DateTime? _examDate;
    [ObservableProperty] private string? _physicist;
    [ObservableProperty] private string? _notes;

    [ObservableProperty] private string _examType;

    partial void OnExamTypeChanged(string value)
    {
        Methods = DoseWorksheet.MethodsFor(value);
        Method = Methods.FirstOrDefault();
    }

    [ObservableProperty] private IReadOnlyList<string> _methods = Array.Empty<string>();
    [ObservableProperty] private string? _method;

    partial void OnMethodChanged(string? value) => BuildFields();

    public ObservableCollection<DoseFieldViewModel> Fields { get; } = new();

    [ObservableProperty] private IReadOnlyList<string> _steps = Array.Empty<string>();
    [ObservableProperty] private IReadOnlyList<string> _resultLines = Array.Empty<string>();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => !string.IsNullOrWhiteSpace(Problem);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _patientMrnError;
    [ObservableProperty] private string? _patientDobError;
    [ObservableProperty] private string? _examDateError;

    partial void OnPatientMrnChanged(string? value) => PatientMrnError = null;
    partial void OnPatientDobChanged(DateTime? value) => PatientDobError = null;
    partial void OnExamDateChanged(DateTime? value) => ExamDateError = null;

    public int? SavedId { get; private set; }

    /// <summary>The last calculation (kept up to date as values change).</summary>
    public DoseCalculation Calculation { get; private set; } = new(new Dictionary<string, double?>(), Array.Empty<string>(), "Enter the values.");

    private void BuildFields()
    {
        if (Methods.Count == 0) Methods = DoseWorksheet.MethodsFor(ExamType);
        foreach (var f in Fields) _values[f.Field.Key] = f.Value;
        Fields.Clear();
        foreach (var field in DoseWorksheet.FieldsFor(ExamType, Method))
            Fields.Add(new DoseFieldViewModel(field, _values.TryGetValue(field.Key, out var v) ? v : null, Recalculate));
        Recalculate();
    }

    private Dictionary<string, string?> CurrentInputs()
    {
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Fields)
            if (!string.IsNullOrWhiteSpace(f.Value)) inputs[f.Field.Key] = f.Value!.Trim();
        return inputs;
    }

    private void Recalculate()
    {
        Calculation = DoseWorksheet.Calculate(ExamType, Method, CurrentInputs(), typed: true);
        Steps = Calculation.Steps;
        ResultLines = Calculation.Results.Where(r => r.Value is not null).Select(r => $"{r.Key}: {DoseWorksheet.F(r.Value!.Value)}").ToList();
        Problem = Calculation.Problem;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = PatientMrnError = PatientDobError = ExamDateError = null;
        if (ExamDate?.Date is not { } examDate)
        {
            ValidationMessage = ExamDateError = "Required: Exam date";
            return;
        }

        var dob = PatientDob?.Date;

        Recalculate();
        if (!Calculation.IsComplete)
        {
            ValidationMessage = Calculation.Problem ?? "The calculation isn't complete.";
            return;
        }

        var report = new DoseReport
        {
            Id = _existing?.Id, SiteId = Site.SiteID ?? 0, PatientMrn = PatientMrn?.Trim() ?? string.Empty, PatientName = PatientName,
            PatientDob = dob, ExamType = ExamType, ExamDate = examDate, Physicist = Physicist, Method = Method, Notes = Notes,
            Inputs = CurrentInputs(),
            Results = Calculation.Results.ToDictionary(r => r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase),
            UnitIds = Units.Where(u => u.IsSelected && u.Unit.id is not null).Select(u => u.Unit.id!.Value).ToList()
        };
        if (DoseReports.Problem(report) is { } problem)
        {
            ValidationMessage = problem;
            // The field the problem is about, in DoseReports.Problem's order (site, MRN, exam type, exam date, date of birth).
            if (report.SiteId > 0)
            {
                if (string.IsNullOrWhiteSpace(report.PatientMrn) || report.PatientMrn.Trim().Length > 32) PatientMrnError = problem;
                else if (DoseReport.ExamTypes.Contains(report.ExamType))
                {
                    if (report.ExamDate > DateTime.Today.AddDays(1)) ExamDateError = problem;
                    else if (report.PatientDob is { } born && born > report.ExamDate) PatientDobError = problem;
                }
            }

            return;
        }

        ValidationMessage = Attempt(() => SavedId = DoseReports.Save(report), "Could not save the report.");
        if (ValidationMessage is not null) return;

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
