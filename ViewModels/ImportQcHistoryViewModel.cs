using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Import QC history… (QC page, a unit's ⋯ menu, QC.10): the Columns step maps each column of a QC log to Date, Check, Value,
/// Performed by or Notes (guessed from the headers, shared block #17); Preview checks every row against the unit's checks and
/// records and shows what it adds or why a row is skipped; Import adds them in one transaction, so the trend starts with the
/// unit's history.
/// </summary>
public sealed partial class ImportQcHistoryViewModel : ViewModelBase
{
    /// <summary>The rows Preview lists (skipped ones first); the rest are counted.</summary>
    public const int PreviewRows = 200;

    private readonly DialogManager _dialog;
    private readonly CsvTable _table;
    private readonly int _unitId;
    private readonly Func<int, (List<QcCheck> Checks, List<(int CheckId, DateTime Day, double? Value)> Stored)> _read;
    private readonly Func<QcHistoryPlan, string, int> _import;

    /// <param name="read">Reads the unit's checks and stored records (<see cref="QcHistoryImport.ReadUnit"/>; tests pass their own).</param>
    /// <param name="import">Adds the records (<see cref="QcHistoryImport.Import"/>; tests pass their own).</param>
    public ImportQcHistoryViewModel(DialogManager dialog, string fileName, CsvTable table, int unitId, string unitLabel,
        Func<int, (List<QcCheck>, List<(int, DateTime, double?)>)> read, Func<QcHistoryPlan, string, int> import)
    {
        _dialog = dialog;
        _table = table;
        _unitId = unitId;
        _read = read;
        _import = import;
        FileName = fileName;
        UnitLabel = unitLabel;
        Columns = CsvColumnRow.For(table, QcHistoryImport.Fields, QcHistoryImport.GuessMapping(table.Headers).Select(QcHistoryImport.Info).ToList());
    }

    /// <summary>The dialog over the database of this installation.</summary>
    public static ImportQcHistoryViewModel Create(DialogManager dialog, string fileName, CsvTable table, int unitId, string unitLabel) =>
        new(dialog, fileName, table, unitId, unitLabel, QcHistoryImport.ReadUnit, (plan, source) => QcHistoryImport.Import(plan, source, DateTime.Now, GlobalConfig.currentUser?.DisplayName));

    public string FileName { get; }
    public string UnitLabel { get; }

    public string Lead => IsPreview
        ? $"{FileName} → {UnitLabel}: {Plan?.Summary}{(Plan?.Span is { } span ? $" · {span}" : string.Empty)}. Records already stored are skipped."
        : $"{FileName}: {_table.Rows.Count.Plural("row")} for {UnitLabel}. Choose the field each column fills; columns set to (don't import) are left out.";

    public ObservableCollection<CsvColumnRow> Columns { get; }

    public ObservableCollection<Models.Qc.QcHistoryRow> Rows { get; } = new();

    /// <summary>Add missing checks: a check name the unit lacks becomes a daily check with no limits (off: such rows are skipped).</summary>
    [ObservableProperty] private bool _addMissingChecks;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsColumns), nameof(Lead), nameof(PrimaryText))]
    private bool _isPreview;

    public bool IsColumns => !IsPreview;

    public string PrimaryText => IsPreview ? "Import" : "Preview";

    [ObservableProperty] private string? _validationMessage;

    /// <summary>"and 640 more rows" under a long preview.</summary>
    [ObservableProperty] private string? _moreText;

    public QcHistoryPlan? Plan { get; private set; }

    /// <summary>How many records Import added; null until it ran.</summary>
    public int? Imported { get; private set; }

    public IReadOnlyList<QcHistoryField> Mapping => Columns.Select(c => ((QcHistoryFieldInfo)c.Field).Field).ToList();

    /// <summary>Preview in the Columns step, Import in Preview (Enter in the dialog).</summary>
    [RelayCommand]
    private void Next()
    {
        ValidationMessage = null;
        if (!IsPreview)
        {
            if (QcHistoryImport.MappingProblem(Mapping) is { } problem)
            {
                ValidationMessage = problem;
                return;
            }

            QcHistoryPlan? plan = null;
            if (Attempt(() =>
                {
                    var (checks, stored) = _read(_unitId);
                    plan = QcHistoryImport.Plan(_unitId, _table, Mapping, checks, stored, AddMissingChecks, DateTime.Today);
                }, "Could not read the unit's checks and records to compare with.") is { } failed)
            {
                ValidationMessage = failed;
                return;
            }

            Plan = plan;
            Rows.Clear();
            var shown = plan!.Rows.Where(r => r.IsSkipped).Concat(plan.Rows.Where(r => !r.IsSkipped)).Take(PreviewRows).ToList();
            foreach (var row in shown) Rows.Add(row);
            MoreText = plan.Rows.Count > shown.Count ? $"and {(plan.Rows.Count - shown.Count).Plural("more row")}" : null;
            if (_table.Rows.Count > QcHistoryImport.MaxRows)
                ValidationMessage = $"Only the first {QcHistoryImport.MaxRows} rows are read. Split the file to import the rest.";
            IsPreview = true;
            return;
        }

        if (Plan is not { } ready || ready.Ready.Count == 0)
        {
            ValidationMessage = "Nothing to import: every row is skipped.";
            return;
        }

        var added = 0;
        if (Attempt(() => added = _import(ready, FileName), "Could not import. No record was added.") is { } error)
        {
            ValidationMessage = error;
            return;
        }

        Imported = added;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>Back to the Columns step from Preview.</summary>
    [RelayCommand]
    private void Back()
    {
        ValidationMessage = null;
        IsPreview = false;
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
