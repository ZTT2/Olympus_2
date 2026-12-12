using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

/// <summary>
/// Adds or edits a QC check: its name, how often (with a daily check's working days), and the acceptable range. It is shown
/// in the QC page's side sheet (QC-06, <see cref="QualityControlViewModel.CheckSheet"/>): Save and Cancel in the footer,
/// Retire in the sheet's ⋯ menu.
/// </summary>
public partial class QcCheckEditorViewModel : ViewModelBase
{
    private readonly QcCheck _check;

    public QcCheckEditorViewModel(QcCheck check)
    {
        _check = check.Copy();   // edited here, so a refused save leaves the check the page shows as it was (A18-15)
        Existing = check.Id is null ? null : check;
        _name = check.Name;
        _frequency = check.Frequency;
        _lowText = check.LowLimit?.ToString(CultureInfo.CurrentCulture);
        _highText = check.HighLimit?.ToString(CultureInfo.CurrentCulture);
        _units = check.Units;
        _procedure = check.Procedure;
        Photos = new RecordAttachmentListViewModel(QcProcedure.PhotoTable, () => !IsNew && HomeViewModel.CanOpenPhysicistApplications);
        if (check.Id is { } id) _ = Photos.ShowAsync(id);
    }

    /// <summary>The sheet the editor is shown in; Save and Cancel close it.</summary>
    public SideSheetState<QcCheckEditorViewModel>? Sheet { get; init; }

    /// <summary>The check being edited; null for a new one (Retire is then off).</summary>
    public QcCheck? Existing { get; }

    public bool IsNew => Existing is null;

    public string DialogTitle => IsNew ? "Add check" : "Edit check";
    public string SaveText => IsNew ? "Add check" : "Save";
    public IReadOnlyList<string> Frequencies => QcCheck.Frequencies;

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string _frequency;
    [ObservableProperty] private string? _lowText;
    [ObservableProperty] private string? _highText;
    [ObservableProperty] private string? _units;

    /// <summary>The procedure card's steps (QC.13), one per line: shown where the value is recorded.</summary>
    [ObservableProperty] private string? _procedure;

    /// <summary>The check's reference photo and other files (QC.13, shared block 1); added once the check is saved.</summary>
    public RecordAttachmentListViewModel Photos { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>A field changed since the editor opened: closing the sheet asks first.</summary>
    [ObservableProperty] private bool _isDirty;

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _lowLimitError;
    [ObservableProperty] private string? _highLimitError;

    partial void OnNameChanged(string? value) => NameError = null;
    partial void OnLowTextChanged(string? value) => LowLimitError = null;
    partial void OnHighTextChanged(string? value) => HighLimitError = null;

    private static readonly HashSet<string> EditableFields =
        [nameof(Name), nameof(Frequency), nameof(LowText), nameof(HighText), nameof(Units), nameof(Procedure)];

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && EditableFields.Contains(name)) IsDirty = true;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = NameError = LowLimitError = HighLimitError = WorkingDaysError = null;
        var lowIsNumber = Limit(LowText, out var low);
        var highIsNumber = Limit(HighText, out var high);
        if (!lowIsNumber || !highIsNumber)
        {
            ValidationMessage = "Limits must be numbers (or left empty).";
            if (!lowIsNumber) LowLimitError = ValidationMessage;
            if (!highIsNumber) HighLimitError = ValidationMessage;
            return;
        }

        _check.Name = Name?.Trim() ?? string.Empty;
        _check.Frequency = Frequency;
        _check.LowLimit = low;
        _check.HighLimit = high;
        _check.Units = Units;
        if ((Procedure?.Length ?? 0) > QcProcedure.MaxLength)
        {
            ValidationMessage = $"The procedure is over {QcProcedure.MaxLength} characters.";
            return;
        }

        _check.Procedure = QcProcedure.Clean(Procedure);
        _check.WorkingDays = SelectedWorkingDays;
        if (QualityControl.Problem(_check) is { } problem)
        {
            ValidationMessage = problem;
            // The field the problem is about, in QualityControl.Problem's order (name, frequency, limits).
            if (string.IsNullOrWhiteSpace(_check.Name)) NameError = problem;
            else if (QcCheck.Frequencies.Contains(_check.Frequency) && low > high) LowLimitError = problem;
            else if (problem == QualityControl.NoWorkingDays) WorkingDaysError = problem;
            return;
        }

        ValidationMessage = Attempt(() =>
        {
            if (_check.Id is null) QualityControl.AddCheck(_check);
            else QualityControl.UpdateCheck(_check);
        }, "Could not save the check.");
        if (ValidationMessage is not null) return;

        IsDirty = false;
        Saved = true;
        Sheet?.Close(saved: true);
    }

    /// <summary>The last Save wrote the check.</summary>
    public bool Saved { get; private set; }

    private static bool Limit(string? text, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!DoseWorksheet.TryNumber(text.Trim(), out var v)) return false;
        value = v;
        return true;
    }

    [RelayCommand]
    private void Cancel() => Sheet?.Close(saved: false);
}
