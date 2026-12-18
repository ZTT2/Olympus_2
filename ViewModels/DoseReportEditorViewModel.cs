using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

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

/// <summary>
/// Adds or edits a dosimetry report: the patient, the exam, the units used, and a worksheet that calculates the dose
/// as values are typed. Changing the exam type or method keeps any value whose field is still on the worksheet.
/// </summary>
public partial class DoseReportEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly DoseReport? _existing;
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="existing">The report to edit, or to copy from when <paramref name="copy"/>; null for a new, empty report.</param>
    /// <param name="copy">A new report with <paramref name="existing"/>'s values and today's exam date (Duplicate Report).</param>
    /// <param name="prefill">A new report started from <paramref name="existing"/> as a draft (a dose monitoring study, DOS.06): its exam date and notes are kept.</param>
    public DoseReportEditorViewModel(DialogManager dialog, Sites? site, IReadOnlyList<Units> siteUnits, DoseReport? existing, bool copy = false,
        bool prefill = false)
    {
        _dialog = dialog;
        _startedWithoutSite = site is null;
        _existing = copy || prefill ? null : existing;
        _site = site;
        _patientMrn = existing?.PatientMrn;
        _patientName = existing?.PatientName;
        _patientDob = existing?.PatientDob?.Date;
        _examDate = (copy ? DateTime.Today : existing?.ExamDate ?? DateTime.Today).Date;
        _physicist = copy || prefill ? GlobalConfig.currentUser?.DisplayName ?? existing?.Physicist : existing?.Physicist ?? GlobalConfig.currentUser?.DisplayName;
        _notes = copy ? null : existing?.Notes;
        _followUpPlan = copy || prefill ? null : existing?.FollowUpPlan;
        if (existing is not null)
            foreach (var (k, v) in existing.Inputs) _values[k] = v;
        _skinDoseEvents = existing?.Inputs.TryGetValue(SkinDoseMaps.InputKey, out var events) == true ? events.NullIfBlank() : null;
        _unitPicker = new DoseUnitPicker(siteUnits.Select(u => new DoseUnitChoice(u, existing?.UnitIds.Contains(u.id ?? -1) == true)));
        _unitPicker.Selected.CollectionChanged += (_, _) => LoadProtocols();
        _examType = existing?.ExamType ?? DoseReport.Radiography;
        _method = existing?.Method ?? DoseWorksheet.MethodsFor(_examType).FirstOrDefault();
        BuildFields();
        StartTrackingChanges();
    }

    /// <summary>The site the report is filed under; null until chosen when the report is started in All sites (DOS-01).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DialogTitle), nameof(BackText), nameof(HasSite))]
    private Sites? _site;

    public bool HasSite => Site is not null;

    /// <summary>The sites a new report can be filed under (the Site box shows while no site is chosen); empty: no Site box.</summary>
    public IReadOnlyList<Sites> SiteChoices { get; init; } = Array.Empty<Sites>();

    /// <summary>A new report with a site box: it was started in All sites, so the site is asked first.</summary>
    public bool CanChooseSite => _existing is null && SiteChoices.Count > 0 && _startedWithoutSite;

    private readonly bool _startedWithoutSite;

    /// <summary>The units of a site, for the Units used box when the site is chosen here.</summary>
    public Func<int?, IReadOnlyList<Units>>? UnitsOf { get; init; }

    partial void OnSiteChanged(Sites? value)
    {
        UnitPicker = new DoseUnitPicker((UnitsOf?.Invoke(value?.SiteID) ?? Array.Empty<Units>()).Select(u => new DoseUnitChoice(u, false)));
        SiteError = null;
        UpdateHistory();
    }

    /// <summary>The Site box's message ("Choose the site the exam was performed at.").</summary>
    [ObservableProperty] private string? _siteError;

    public string DialogTitle => _existing is null ? $"New Dose Report · {Site?.Name ?? "Choose a site"}" : $"Edit Dose Report · {Site?.Name}";
    public IReadOnlyList<string> ExamTypes => DoseReport.ExamTypes;
    /// <summary>The "Units used" dropdown: the site's units grouped by modality group, with search and chips.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Units), nameof(HasNoUnits))]
    private DoseUnitPicker _unitPicker;

    partial void OnUnitPickerChanged(DoseUnitPicker value)
    {
        value.Selected.CollectionChanged += (_, _) =>
        {
            MarkChanged();
            LoadProtocols();
        };
        MarkChanged();
        LoadProtocols();
    }

    public ObservableCollection<DoseUnitChoice> Units => UnitPicker.Choices;
    public bool HasNoUnits => UnitPicker.HasNone;

    [ObservableProperty] private string? _patientMrn;
    [ObservableProperty] private string? _patientName;
    [ObservableProperty] private DateTime? _patientDob;
    [ObservableProperty] private DateTime? _examDate;
    [ObservableProperty] private string? _physicist;
    [ObservableProperty] private string? _notes;

    /// <summary>What happens next for the patient (DOS-05); asked for while the worksheet's result is above a notification level.</summary>
    [ObservableProperty] private string? _followUpPlan;

    [ObservableProperty] private string _examType;

    partial void OnExamTypeChanged(string value)
    {
        Methods = DoseWorksheet.MethodsFor(value);
        Method = Methods.FirstOrDefault();
        OnPropertyChanged(nameof(SkinDoseMap));
        OnPropertyChanged(nameof(HasSkinDoseMap));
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

    partial void OnPatientMrnChanged(string? value)
    {
        PatientMrnError = null;
        UpdateHistory();
    }
    partial void OnPatientDobChanged(DateTime? value) => PatientDobError = null;
    partial void OnExamDateChanged(DateTime? value)
    {
        ExamDateError = null;
        UpdateHistory();
    }

    public int? SavedId { get; private set; }

    /// <summary>The last calculation (kept up to date as values change).</summary>
    public DoseCalculation Calculation { get; private set; } = new(new Dictionary<string, double?>(), Array.Empty<string>(), "Enter the values.");

    private void BuildFields()
    {
        if (Methods.Count == 0) Methods = DoseWorksheet.MethodsFor(ExamType);
        foreach (var f in Fields) _values[f.Field.Key] = f.Value;
        Fields.Clear();
        foreach (var field in DoseWorksheet.FieldsFor(ExamType, Method))
            Fields.Add(new DoseFieldViewModel(field, _values.TryGetValue(field.Key, out var v) ? v : null, () =>
            {
                MarkChanged();
                Recalculate();
            }));
        Recalculate();
        OfferTubeOutput();
        OfferDisplayFactors();
    }

    private Dictionary<string, string?> CurrentInputs()
    {
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Fields)
            if (!string.IsNullOrWhiteSpace(f.Value)) inputs[f.Field.Key] = f.Value!.Trim();
        // The irradiation events of a fluoroscopy report filled from an RDSR (DOS.03) are kept with it, never shown as a value.
        if (ExamType == DoseReport.Fluoroscopy && _skinDoseEvents is { } events) inputs[SkinDoseMaps.InputKey] = events;
        return inputs;
    }

    private void Recalculate()
    {
        Calculation = DoseWorksheet.Calculate(ExamType, Method, CurrentInputs(), typed: true);
        Steps = Calculation.Steps;
        ResultLines = DoseWorksheet.ResultLines(Calculation.Results, Calculation);
        Problem = Calculation.Problem;
        UpdateProtocolCheck();
        UpdateHistory();
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = PatientMrnError = PatientDobError = ExamDateError = SiteError = null;
        if (Site is null)
        {
            ValidationMessage = SiteError = "Choose the site the exam was performed at.";
            return;
        }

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
            Id = _existing?.Id, SiteId = Site?.SiteID ?? 0, PatientMrn = PatientMrn?.Trim() ?? string.Empty, PatientName = PatientName,
            PatientDob = dob, ExamType = ExamType, ExamDate = examDate, Physicist = Physicist, Method = Method, Notes = Notes, FollowUpPlan = FollowUpPlan,
            Inputs = CurrentInputs(),
            Results = Calculation.Results.ToDictionary(r => r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase),
            UnitIds = UnitPicker.SelectedIds.ToList()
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
            else SiteError = problem;

            return;
        }

        ValidationMessage = Attempt(() => SavedId = DoseReports.Save(report), "Could not save the report.");
        if (ValidationMessage is not null) return;

        if (HostClose is { } close) close(true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (HostClose is { } close) close(false);
        else _dialog.Close(this);
    }

    /// <summary>Set when the editor is shown in the Site Workspace's record area (DOS-06) instead of a dialog: Save → true, Cancel → false.</summary>
    public Action<bool>? HostClose { get; set; }
}
