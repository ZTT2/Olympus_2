using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One check of the checklist being edited in the library (QC.06): typed as text, checked on Save.</summary>
public sealed partial class QcChecklistItemRow : ObservableObject
{
    public QcChecklistItemRow(QcChecklistItem? item = null)
    {
        _frequency = item?.Frequency ?? QcCheck.Daily;
        _name = item?.Name;
        _lowText = item?.LowLimit?.ToString(CultureInfo.CurrentCulture);
        _highText = item?.HighLimit?.ToString(CultureInfo.CurrentCulture);
        _units = item?.Units;
        _procedure = item?.Procedure;
        WorkingDays = item?.WorkingDays ?? QcWorkingDays.MondayToFriday;
    }

    public IReadOnlyList<string> Frequencies => QcCheck.Frequencies;

    /// <summary>A daily check's working days, kept as the item had them (Monday to Friday for a new row); edited per unit in the check editor.</summary>
    public int WorkingDays { get; }

    [ObservableProperty] private string _frequency;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _lowText;
    [ObservableProperty] private string? _highText;
    [ObservableProperty] private string? _units;
    [ObservableProperty] private string? _procedure;

    /// <summary>The row as an item, or the reason it can't be one ("Limits must be numbers").</summary>
    public (QcChecklistItem? Item, string? Problem) ToItem()
    {
        if (!Number(LowText, out var low) || !Number(HighText, out var high))
            return (null, $"{Name.TextOr("A check")}: limits must be numbers (or left empty).");
        string? procedure;
        try
        {
            procedure = QcProcedure.Clean(Procedure);
        }
        catch (ArgumentException e)
        {
            return (null, $"{Name.TextOr("A check")}: {e.Message}");
        }

        var days = Frequency == QcCheck.Weekly ? QcWorkingDays.EveryDay : WorkingDays & QcWorkingDays.EveryDay;
        return (new QcChecklistItem(Frequency, Name?.Trim() ?? string.Empty, low, high, Units.NullIfBlank(), days == 0 ? QcWorkingDays.MondayToFriday : days, procedure), null);
    }

    private static bool Number(string? text, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!DoseWorksheet.TryNumber(text.Trim(), out var v)) return false;
        value = v;
        return true;
    }
}

/// <summary>
/// Checklist library… (QC page, QC.06): the practice's own named QC checklists per modality. Pick one to edit its checks (or start
/// a new one from the ACR starter or from the open unit's checks); Save publishes a new version when the checks changed. Apply puts
/// the current version on the open unit (checks of the same name are updated in place, so their trend stays one line), and the
/// list under it names the units that run an older version, each with Update.
/// </summary>
public sealed partial class QcChecklistLibraryViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units? _unit;
    private readonly IReadOnlyList<QcCheck> _unitChecks;

    /// <param name="unit">The unit open on the QC page (Apply and "From this unit" use it); null when none is open.</param>
    /// <param name="unitChecks">That unit's active checks.</param>
    public QcChecklistLibraryViewModel(DialogManager dialog, Units? unit, IReadOnlyList<QcCheck> unitChecks)
    {
        _dialog = dialog;
        _unit = unit;
        _unitChecks = unitChecks;
        OldUses.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoOldUses));
        Reload(null);
    }

    public BulkObservableCollection<QcChecklist> Checklists { get; } = new();
    public ObservableCollection<QcChecklistItemRow> Items { get; } = new();
    public BulkObservableCollection<QcChecklistVersion> Versions { get; } = new();
    public BulkObservableCollection<QcChecklistUse> OldUses { get; } = new();

    public IReadOnlyList<string> ModalityChoices { get; } = Modalities.All;

    /// <summary>Something was saved or applied: the QC page reads its units again when the dialog closes.</summary>
    public bool Changed { get; private set; }

    public bool HasUnit => _unit?.id is not null;
    public string UnitLabel => _unit is null ? string.Empty : QcFleet.Label(_unit, null);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(HasSelection), nameof(EditorTitle), nameof(SaveText))]
    private QcChecklist? _selectedChecklist;

    /// <summary>The editor shows a new checklist (not yet saved).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(EditorTitle), nameof(SaveText))]
    private bool _isNew;

    public bool HasSelection => SelectedChecklist is not null;
    public bool IsEditing => IsNew || SelectedChecklist is not null;
    public bool HasNoChecklists => Checklists.Count == 0;
    public bool HasNoOldUses => OldUses.Count == 0;

    public string EditorTitle => IsNew ? "New checklist" : SelectedChecklist is { } c ? $"{c.Name} · version {c.CurrentVersionNumber}" : string.Empty;
    public string SaveText => IsNew ? "Save Version 1" : $"Save Version {(SelectedChecklist?.CurrentVersionNumber ?? 0) + 1}";

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _modality;
    [ObservableProperty] private string? _changeNote;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>"2 checks added · 1 updated" for Apply, or why it can't apply.</summary>
    [ObservableProperty] private string? _applyPreview;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private QcChecklistApplyPlan? _applyPlan;

    /// <summary>"Units on an older version: 3" over the library list.</summary>
    [ObservableProperty] private string _lead = string.Empty;

    public string ApplyText => HasUnit ? $"Apply to {UnitLabel}" : "Apply";

    partial void OnSelectedChecklistChanged(QcChecklist? value)
    {
        if (value is null) return;
        IsNew = false;
        ValidationMessage = null;
        Show(value);
    }

    private void Reload(int? select)
    {
        if (Attempt(() =>
            {
                var lists = QcChecklistLibrary.List();
                var old = QcChecklistLibrary.Uses(oldOnly: true);
                Checklists.ReplaceAll(lists);
                Lead = old.Count == 0
                    ? "The practice's own QC checklists. Every unit runs the current version of the checklists it uses."
                    : $"The practice's own QC checklists. {old.Select(u => u.UnitId).Distinct().Count().Plural("unit")} run an older version.";
            }, "Could not read the checklist library.") is { } error)
        {
            ValidationMessage = error;
            return;
        }

        OnPropertyChanged(nameof(HasNoChecklists));
        SelectedChecklist = select is { } id ? Checklists.FirstOrDefault(c => c.Id == id) : null;
        if (SelectedChecklist is null && !IsNew) ClearEditor();
    }

    private void ClearEditor()
    {
        Items.Clear();
        Versions.Clear();
        OldUses.Clear();
        ApplyPlan = null;
        ApplyPreview = null;
    }

    private void Show(QcChecklist checklist)
    {
        Name = checklist.Name;
        Modality = checklist.Modality;
        ChangeNote = null;
        Items.Clear();
        if (Attempt(() =>
            {
                Versions.ReplaceAll(QcChecklistLibrary.Versions(checklist.Id));
                OldUses.ReplaceAll(QcChecklistLibrary.Uses(oldOnly: true).Where(u => u.ChecklistId == checklist.Id));
                foreach (var item in Versions.FirstOrDefault()?.Items ?? []) Items.Add(new QcChecklistItemRow(item));
                ApplyPlan = checklist.CurrentVersionId is { } version && _unit?.id is { } unitId ? QcChecklistLibrary.PlanFor(version, unitId) : null;
            }, "Could not read the checklist.") is { } error)
            ValidationMessage = error;
        ApplyPreview = ApplyPlan?.Summary ?? (HasUnit ? null : "Open a unit on the QC page to apply a checklist to it.");
    }

    /// <summary>New Checklist: an empty editor for the open unit's modality.</summary>
    [RelayCommand]
    private void NewChecklist()
    {
        SelectedChecklist = null;
        IsNew = true;
        ValidationMessage = null;
        Name = null;
        Modality = _unit?.Modality;
        ChangeNote = null;
        ClearEditor();
        Items.Add(new QcChecklistItemRow());
    }

    [RelayCommand]
    private void AddItem() => Items.Add(new QcChecklistItemRow());

    [RelayCommand]
    private void RemoveItem(QcChecklistItemRow? row)
    {
        if (row is not null) Items.Remove(row);
    }

    /// <summary>Fills the checks from the ACR starter of the chosen modality (adds the ones not on the list yet).</summary>
    [RelayCommand]
    private void AddStarter() => AddItems(QcChecklistLibrary.StarterItems(Modality), "The ACR starter has no checks for this modality.");

    /// <summary>Fills the checks from the open unit's checklist (adds the ones not on the list yet).</summary>
    [RelayCommand]
    private void AddFromUnit() => AddItems(_unitChecks.Select(QcChecklistItem.Of).ToList(), "The open unit has no checks.");

    private void AddItems(IReadOnlyList<QcChecklistItem> items, string none)
    {
        ValidationMessage = items.Count == 0 ? none : null;
        foreach (var blank in Items.Where(r => string.IsNullOrWhiteSpace(r.Name)).ToList()) Items.Remove(blank);
        var names = Items.Select(r => r.Name.Norm()).ToHashSet();
        foreach (var item in items.Where(i => names.Add(i.Name.Norm()))) Items.Add(new QcChecklistItemRow(item));
    }

    /// <summary>Save: a new checklist, or the next version of the selected one when its checks changed (a name change alone makes no version).</summary>
    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (!IsEditing) return;
        var items = new List<QcChecklistItem>();
        foreach (var row in Items.Where(r => !string.IsNullOrWhiteSpace(r.Name) || !string.IsNullOrWhiteSpace(r.LowText) || !string.IsNullOrWhiteSpace(r.HighText)))
        {
            var (item, problem) = row.ToItem();
            if (problem is not null)
            {
                ValidationMessage = problem;
                return;
            }

            items.Add(item!);
        }

        if (QcChecklistLibrary.Problem(Name, items) is { } invalid)
        {
            ValidationMessage = invalid;
            return;
        }

        int? keep = null;
        int? number = null;
        var isNew = IsNew;
        if (Attempt(() =>
            {
                if (isNew) keep = QcChecklistLibrary.Create(Name!, Modality, items, DateTime.Now);
                else
                {
                    keep = SelectedChecklist!.Id;
                    number = QcChecklistLibrary.SaveVersion(keep.Value, Name!, Modality, items, ChangeNote, DateTime.Now);
                }
            }, "Could not save the checklist.") is { } error)
        {
            ValidationMessage = error;
            return;
        }

        Changed = true;
        IsNew = false;
        Reload(keep);
        ValidationMessage = isNew ? "Saved as version 1." : number is { } n ? $"Saved as version {n}." : "Saved. The checks are the same, so no new version.";
    }

    /// <summary>Takes the selected checklist out of the library (units keep their checks as they are).</summary>
    [RelayCommand]
    private void RemoveChecklist()
    {
        if (SelectedChecklist is not { } checklist) return;
        if (Attempt(() => QcChecklistLibrary.Remove(checklist.Id), "Could not remove the checklist.") is { } error)
        {
            ValidationMessage = error;
            return;
        }

        Changed = true;
        Reload(null);
    }

    private bool CanApply() => ApplyPlan is { IsEmpty: false };

    /// <summary>Applies the current version to the open unit (all or nothing).</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        if (ApplyPlan is not { IsEmpty: false } plan || SelectedChecklist is not { } checklist) return;
        var summary = plan.Summary;
        if (Attempt(() => QcChecklistLibrary.Apply(plan, DateTime.Now), "Could not apply the checklist. Nothing was changed.") is { } error)
        {
            ValidationMessage = error;
            return;
        }

        Changed = true;
        Reload(checklist.Id);
        ValidationMessage = $"{UnitLabel}: {summary}.";
    }

    /// <summary>Update (a unit on an older version): applies the current version to that unit.</summary>
    [RelayCommand]
    private void UpdateUse(QcChecklistUse? use)
    {
        if (use is null || SelectedChecklist is not { CurrentVersionId: { } version } checklist) return;
        string summary = string.Empty;
        if (Attempt(() =>
            {
                var plan = QcChecklistLibrary.PlanFor(version, use.UnitId);
                summary = plan.Summary;
                QcChecklistLibrary.Apply(plan, DateTime.Now);
            }, "Could not update the unit. Nothing was changed.") is { } error)
        {
            ValidationMessage = error;
            return;
        }

        Changed = true;
        Reload(checklist.Id);
        ValidationMessage = $"{use.UnitLabel}: {summary}.";
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = Changed });
}
