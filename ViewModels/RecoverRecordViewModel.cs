using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Comparison;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One kind of record the dialog lists ("Units").</summary>
public sealed record RecoveryKindChoice(RecoveryKind Kind, string Label);

/// <summary>
/// Recover a Record… (ADM.19), opened from Administration › Backups and recovery: choose a backup in the Backups folder and a
/// kind (sites, units, tests), find the record, and see the backup's copy beside the current one, changed fields marked. A
/// changed record asks first: Restore Backup Version, Keep Current Version or Cancel; a deleted one says what comes back with
/// it. Nothing is written until Restore (<see cref="RecordRecovery.Restore"/>, administrators only). The dialog stays open so
/// several records can be recovered; <see cref="Restored"/> counts the records brought back or changed.
/// </summary>
public sealed partial class RecoverRecordViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private List<RecoverableRecord> _all = [];

    public RecoverRecordViewModel(DialogManager dialog, IReadOnlyList<BackupInfo> backups, BackupInfo? selected)
    {
        _dialog = dialog;
        Backups = backups;
        _selectedKind = Kinds[1];
        _selectedBackup = selected is not null ? backups.FirstOrDefault(b => b.Path == selected.Path) ?? backups.FirstOrDefault() : backups.FirstOrDefault();
        LoadRecords();
    }

    public string DialogTitle => "Recover a Record";

    public string Lead => "Bring back one site, unit or test from a backup without replacing the whole database. Nothing changes until you restore.";

    public IReadOnlyList<BackupInfo> Backups { get; }

    public bool HasBackups => Backups.Count > 0;

    public IReadOnlyList<RecoveryKindChoice> Kinds { get; } =
    [
        new(RecoveryKind.Site, "Sites"), new(RecoveryKind.Unit, "Units"), new(RecoveryKind.Test, "Tests")
    ];

    [ObservableProperty] private BackupInfo? _selectedBackup;

    [ObservableProperty] private RecoveryKindChoice _selectedKind;

    [ObservableProperty] private string? _searchText;

    /// <summary>Only the records that were deleted or changed since the backup (on by default).</summary>
    [ObservableProperty] private bool _onlyDifferent = true;

    public BulkObservableCollection<RecoverableRecord> Records { get; } = new();

    [ObservableProperty] private string _listSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private RecoverableRecord? _selectedRecord;

    public bool HasSelection => SelectedRecord is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasComparison), nameof(CanRestore), nameof(IsConflict), nameof(IsDeletedRecord), nameof(ShowsCompare), nameof(PrimaryText),
        nameof(StateText), nameof(BringsText), nameof(Refusal), nameof(HasRefusal), nameof(NoDifferences))]
    private RecoveryComparison? _comparison;

    [ObservableProperty] private CompareTableViewModel? _table;

    public bool HasComparison => Comparison is not null;

    public bool CanRestore => Comparison?.CanRestore == true;

    /// <summary>The current record has newer changes than the backup: ask which version to keep.</summary>
    public bool IsConflict => Comparison?.Record.State == RecoveryState.Changed;

    public bool IsDeletedRecord => Comparison?.Record.State == RecoveryState.Deleted;

    /// <summary>The side-by-side table: a record that is still in the current database.</summary>
    public bool ShowsCompare => HasComparison && !IsDeletedRecord;

    public bool NoDifferences => Comparison is { HasDifferences: false };

    public string PrimaryText => IsDeletedRecord ? "Restore Record" : "Restore Backup Version";

    public string StateText => Comparison?.Record.State switch
    {
        RecoveryState.Deleted => "This record is not in the current database. Restoring adds it back as it was in the backup.",
        RecoveryState.Changed => "The current record was changed after this backup. Compare the two versions and choose which to keep.",
        RecoveryState.Same => "The current record is the same as the backup copy. There is nothing to restore.",
        _ => string.Empty
    };

    public string? BringsText => Comparison is { Brings.Count: > 0 } c ? "Also brings back " + string.Join(", ", c.Brings) + "." : null;

    public string? Refusal => Comparison?.Refusal;

    public bool HasRefusal => Refusal is not null;

    /// <summary>The last restore's sentence, or a problem, shown under the comparison.</summary>
    [ObservableProperty] private string? _message;

    [ObservableProperty] private bool _messageIsError;

    /// <summary>How many records the restores in this dialog brought back or changed.</summary>
    public int Restored { get; private set; }

    partial void OnSelectedBackupChanged(BackupInfo? value) => LoadRecords();

    partial void OnSelectedKindChanged(RecoveryKindChoice value) => LoadRecords();

    partial void OnSearchTextChanged(string? value) => ApplyFilter();

    partial void OnOnlyDifferentChanged(bool value) => ApplyFilter();

    partial void OnSelectedRecordChanged(RecoverableRecord? value) => LoadComparison();

    /// <summary>Reads the chosen backup's records of the chosen kind (off the UI thread), then filters them.</summary>
    private void LoadRecords()
    {
        Comparison = null;
        Table = null;
        if (SelectedBackup is not { } backup)
        {
            _all = [];
            ApplyFilter();
            return;
        }

        var kind = SelectedKind.Kind;
        _ = Loading.RunHeavy("records", () => RecordRecovery.Records(backup.Path, kind), records =>
        {
            _all = records.ToList();
            ApplyFilter();
        });
    }

    private void ApplyFilter()
    {
        var text = SearchText?.Trim();
        var shown = _all.Where(r => !OnlyDifferent || r.State != RecoveryState.Same)
            .Where(r => string.IsNullOrEmpty(text) || (r.Label + " " + r.Detail).Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        var selected = SelectedRecord?.Uid;
        Records.ReplaceAll(shown);
        SelectedRecord = Records.FirstOrDefault(r => r.Uid == selected);
        var noun = SelectedKind.Label.ToLowerInvariant();
        ListSummary = _all.Count == 0
            ? $"No {noun} in this backup."
            : $"{shown.Count} of {_all.Count} {noun}{(shown.Count >= RecordRecovery.ListLimit ? " (search to narrow the list)" : string.Empty)}";
    }

    private void LoadComparison()
    {
        if (SelectedRecord is not { } record || SelectedBackup is not { } backup)
        {
            Loading.Forget("comparison");
            Comparison = null;
            Table = null;
            return;
        }

        Message = null;
        _ = Loading.Run("comparison", () => RecordRecovery.Compare(backup.Path, record.Kind, record.Uid), ShowComparison);
    }

    private void ShowComparison(RecoveryComparison comparison)
    {
        Comparison = comparison;
        if (comparison.Record.State == RecoveryState.Deleted)
        {
            Table = null;   // nothing to set beside it: the view lists the backup's values
            return;
        }

        var fields = comparison.Fields.Select(f => new CompareField(f.Column, f.Label)).ToList();
        var items = new List<CompareItem>
        {
            new("Backup copy", comparison.Fields.ToDictionary(f => f.Column, f => f.Backup)),
            new("Current", comparison.Fields.ToDictionary(f => f.Column, f => f.Current))
        };
        Table = new CompareTableViewModel(items, fields) { OnlyDifferences = comparison.Record.State == RecoveryState.Changed };
    }

    /// <summary>Restores the backup version (or the deleted record) and reads the list again.</summary>
    [RelayCommand]
    private void Restore()
    {
        if (Comparison is not { CanRestore: true } seen || SelectedBackup is not { } backup) return;
        RecoveryResult? result = null;
        var problem = Attempt(() => result = RecordRecovery.Restore(backup.Path, seen), "The record could not be restored.");
        if (problem is not null)
        {
            Message = problem;
            MessageIsError = true;
            return;
        }

        Restored += result!.Records;
        var done = result.Message;
        LoadRecords();
        Message = done;
        MessageIsError = false;
    }

    /// <summary>Keeps the current version: nothing is written.</summary>
    [RelayCommand]
    private void KeepCurrent()
    {
        var label = SelectedRecord?.Label;
        SelectedRecord = null;
        Message = label is null ? null : $"Kept the current version of {label}.";
        MessageIsError = false;
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = Restored > 0 });
}
