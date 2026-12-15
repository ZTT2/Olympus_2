using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.PastResults;

/// <summary>
/// Import Past Results (Q37), of one unit or of many: the Columns step maps the columns of a CSV file or an Excel sheet (guessed from
/// the headers, shared block #17), the Preview step answers what is open and shows each row as ready, needing a choice or refused with
/// the reason, and Import adds the ready rows as imported tests in one transaction. Nothing is stored before Import.
/// </summary>
public sealed partial class ImportPastResultsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly byte[] _data;
    private readonly PastUnit? _unit;
    private readonly Func<string, bool> _isTest;
    private readonly Func<PastResultPlan, PastResultSource, int> _import;

    /// <param name="unit">The unit the import was opened from, or null to read each row's unit from the file.</param>
    /// <param name="isTest">Whether a column header names a test of the unit's suite (a table with one test per column).</param>
    /// <param name="earlier">What says that this same file was imported before, or null.</param>
    public ImportPastResultsViewModel(DialogManager dialog, string fileName, byte[] data, IReadOnlyList<SpreadsheetSheet> sheets, PastUnit? unit, PastResultPlanner planner,
        Func<string, bool> isTest, string? earlier, Func<PastResultPlan, PastResultSource, int> import)
    {
        _dialog = dialog;
        _data = data;
        _unit = unit;
        _isTest = isTest;
        _import = import;
        FileName = fileName;
        EarlierNotice = earlier;
        Sheets = sheets;
        Preview = new PastResultPreviewViewModel(planner);
        Preview.PropertyChanged += (_, _) =>
        {
            foreach (var name in new[] { nameof(CanGoOn), nameof(PrimaryText), nameof(FooterText) }) OnPropertyChanged(name);
        };
        _selectedSheet = sheets[0];
        ShowColumns();
    }

    public string FileName { get; }

    /// <summary>"This file was imported before: imported by Dr Test on 2026-12-15." Its rows are then refused as already imported.</summary>
    public string? EarlierNotice { get; }

    public IReadOnlyList<SpreadsheetSheet> Sheets { get; }

    public bool HasSheets => Sheets.Count > 1;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Lead), nameof(LimitNotice))] private SpreadsheetSheet _selectedSheet;

    partial void OnSelectedSheetChanged(SpreadsheetSheet value) => ShowColumns();

    public string Lead => $"{FileName} · {(_unit is { } unit ? unit.Label : "each row names its unit")} · {SelectedSheet.Table.Rows.Count.Plural("row")}";

    /// <summary>Said when the sheet has more rows than one import reads.</summary>
    public string? LimitNotice => SelectedSheet.MoreRows ? $"Only the first {PastResultFile.MaxRows} rows are read. Split the file to import the rest." : null;

    public ObservableCollection<CsvColumnRow> Columns { get; } = new();

    private void ShowColumns()
    {
        var table = SelectedSheet.Table;
        Columns.Clear();
        foreach (var column in CsvColumnRow.For(table, PastResultLines.Fields, PastResultLines.Guess(table.Headers, _isTest, _unit is not null).Select(PastResultLines.Info).ToList())) Columns.Add(column);
    }

    /// <summary>The company that did these tests, when the person types it; kept with each imported test.</summary>
    [ObservableProperty] private string _company = string.Empty;

    public PastResultPreviewViewModel Preview { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsColumns), nameof(PrimaryText), nameof(CanGoOn), nameof(FooterText))] private bool _isPreview;

    public bool IsColumns => !IsPreview;

    public string PrimaryText => IsPreview ? Preview.ImportText : "Preview";

    /// <summary>Import waits for the check that runs and for every open choice.</summary>
    public bool CanGoOn => !IsPreview || Preview.CanImport;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(FooterText))] private string? _validationMessage;

    /// <summary>What went wrong, or what Import waits for.</summary>
    public string? FooterText => ValidationMessage ?? (IsPreview ? Preview.WaitingText : null);

    /// <summary>"42 results imported in 3 tests"; null until Import ran.</summary>
    public string? ResultText { get; private set; }

    /// <summary>Preview in the Columns step, Import in the Preview step.</summary>
    [RelayCommand]
    private async Task Next()
    {
        ValidationMessage = null;
        if (!IsPreview)
        {
            var mapping = Columns.Select(c => ((PastResultFieldInfo)c.Field).Field).ToList();
            if (PastResultLines.MappingProblem(mapping, _unit is not null) is { } problem)
            {
                ValidationMessage = problem;
                return;
            }

            IsPreview = true;
            await Preview.Show(PastResultLines.From(SelectedSheet.Table, mapping, PastResultFile.MaxRows));
            return;
        }

        if (!CanGoOn || Preview.Plan is not { } plan) return;

        var source = new PastResultSource(PastResultSource.Spreadsheet, FileName, _data, Company.NullIfBlank());
        if (Attempt(() => _import(plan, source), "Could not import. Nothing was added.") is { } failed)
        {
            ValidationMessage = failed;
            return;
        }

        ResultText = $"{plan.Ready.Plural("result")} imported in {plan.Sessions.Count.Plural("test")}";
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>Back to the Columns step; the answers given so far stay.</summary>
    [RelayCommand]
    private void Back()
    {
        ValidationMessage = null;
        IsPreview = false;
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
