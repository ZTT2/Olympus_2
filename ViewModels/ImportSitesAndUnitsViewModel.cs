using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Import Sites and Units… (Equipment Manager, physicists and administrators): the Columns step maps each column of a CSV
/// file to a field (guessed from the headers, editable); Preview checks every row against the database and shows what it will
/// create or update, or why it is skipped; Import writes the plan in one transaction (<see cref="EquipmentManager.Import"/>).
/// </summary>
public sealed partial class ImportSitesAndUnitsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly CsvTable _table;
    private readonly Func<ImportExisting> _existing;
    private readonly Func<ImportPlan, ImportResult> _import;

    /// <param name="existing">Reads what the rows are checked against (the database; tests pass their own).</param>
    /// <param name="import">Writes the plan (<see cref="EquipmentManager.Import"/>; tests pass their own).</param>
    public ImportSitesAndUnitsViewModel(DialogManager dialog, string fileName, CsvTable table, Func<ImportExisting> existing,
        Func<ImportPlan, ImportResult> import)
    {
        _dialog = dialog;
        _table = table;
        _existing = existing;
        _import = import;
        FileName = fileName;
        Columns = CsvColumnRow.For(table, EquipmentImport.Fields, EquipmentImport.GuessMapping(table.Headers).Select(EquipmentImport.Info).ToList());
    }

    /// <summary>The dialog over the database of this installation.</summary>
    public static ImportSitesAndUnitsViewModel Create(DialogManager dialog, string fileName, CsvTable table) =>
        new(dialog, fileName, table,
            () => new ImportExisting(EquipmentManager.GetSites(), EquipmentManager.GetUnits(),
                siteId => SiteContacts.ForSite(siteId).Select(c => c.Name).ToList()),
            EquipmentManager.Import);

    public string FileName { get; }

    public string Lead => IsPreview
        ? $"{FileName}: {Plan?.Summary}. Sites are matched by Site ID or name, units by serial number; blank cells change nothing."
        : $"{FileName}: {_table.Rows.Count.Plural("row")}. Choose the field each column fills; columns set to (don't import) are left out.";

    public ObservableCollection<CsvColumnRow> Columns { get; }
    public ObservableCollection<ImportRow> Rows { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsColumns), nameof(Lead), nameof(PrimaryText))]
    private bool _isPreview;

    public bool IsColumns => !IsPreview;

    public string PrimaryText => IsPreview ? "Import" : "Preview";

    [ObservableProperty] private string? _validationMessage;

    /// <summary>The checked rows shown in Preview; null in the Columns step.</summary>
    public ImportPlan? Plan { get; private set; }

    /// <summary>What Import wrote; null until it ran.</summary>
    public ImportResult? Result { get; private set; }

    public IReadOnlyList<ImportField> Mapping => Columns.Select(c => ((ImportFieldInfo)c.Field).Field).ToList();

    /// <summary>Preview in the Columns step, Import in Preview (Enter in the dialog).</summary>
    [RelayCommand]
    private void Next()
    {
        ValidationMessage = null;
        if (!IsPreview)
        {
            if (EquipmentImport.MappingProblem(Mapping) is { } problem)
            {
                ValidationMessage = problem;
                return;
            }
            ImportPlan? plan = null;
            if (Attempt(() => plan = EquipmentImport.Plan(_table, Mapping, _existing()), "Could not read the sites and units to compare with.") is { } failed)
            {
                ValidationMessage = failed;
                return;
            }
            Plan = plan;
            Rows.Clear();
            foreach (var row in plan!.Rows) Rows.Add(row);
            IsPreview = true;
            return;
        }

        if (Plan is not { HasChanges: true } ready)
        {
            ValidationMessage = "Nothing to import: every row is unchanged or skipped.";
            return;
        }
        ImportResult? result = null;
        if (Attempt(() => result = _import(ready), "Could not import. Nothing was changed.") is { } error)
        {
            ValidationMessage = error;
            return;
        }
        Result = result;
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
