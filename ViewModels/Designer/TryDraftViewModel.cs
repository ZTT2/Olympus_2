using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One unit in the Try This Draft On Unit dialog's list: its site, make, model and serial number.</summary>
public sealed class TryDraftUnitRow
{
    /// <summary>Creates the row for a unit and the name of its site.</summary>
    public TryDraftUnitRow(Units unit, string siteName)
    {
        Unit = unit;
        Site = siteName;
    }

    /// <summary>The unit.</summary>
    public Units Unit { get; }

    /// <summary>The site name.</summary>
    public string Site { get; }

    /// <summary>The make, or a dash when the unit has none.</summary>
    public string Make => Show(Unit.Make);

    /// <summary>The model, or a dash when the unit has none.</summary>
    public string Model => Show(Unit.Model);

    /// <summary>The serial number, or a dash when the unit has none.</summary>
    public string Serial => Show(Unit.SerialNumber);

    /// <summary>The text the search box looks in: site, make, model and serial number.</summary>
    public string SearchText => $"{Site} {Unit.Make} {Unit.Model} {Unit.SerialNumber}";

    private static string Show(string? value) => string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();
}

/// <summary>
/// The small dialog behind Try This Draft On Unit: lists the units of the suite's modality (searchable by site, make, model and
/// serial number), notes how many problems the draft has, and lets the administrator start a trial run on the chosen unit.
/// The dialog only picks the unit; <see cref="SuiteDraftViewModel.BuildTrialDialog"/> opens the testing dialog in trial mode.
/// </summary>
public sealed partial class TryDraftViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly List<TryDraftUnitRow> _all = new();

    /// <summary>Creates the dialog for a draft's working definition and the suite's modality.</summary>
    /// <param name="dialog">The dialog manager that shows this dialog.</param>
    /// <param name="draft">The draft's working definition, including unsaved edits.</param>
    /// <param name="modality">The suite's modality; only units of it are listed.</param>
    /// <param name="problems">The draft's current problems for the note; null checks the definition on its own.</param>
    public TryDraftViewModel(DialogManager dialog, SuiteDefinition draft, string modality, IReadOnlyCollection<SuiteProblem>? problems = null)
    {
        _dialog = dialog;
        Draft = draft;
        Modality = Modalities.Normalize(modality) ?? modality ?? string.Empty;
        problems ??= SuiteValidator.Validate(draft, null, null, Modality, null, SuiteManager.StepImageExists);
        var errors = problems.Count(p => p.IsError);
        var warnings = problems.Count(p => p.Severity == ProblemSeverity.Warning);
        ProblemsNote = errors == 0 && warnings == 0 ? string.Empty
            : $"This draft has {Count(errors, "error")} and {Count(warnings, "warning")}. The trial run still opens; a test with a problem shows as incomplete.";

        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
        foreach (var unit in EquipmentManager.GetUnits().Where(u => Modalities.Normalize(u.Modality) == Modality))
            _all.Add(new TryDraftUnitRow(unit, unit.SiteID is { } id && sites.TryGetValue(id, out var name) ? name : string.Empty));
        _all.Sort((a, b) => string.Compare(a.SearchText, b.SearchText, StringComparison.OrdinalIgnoreCase));
        ApplyFilter();
    }

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";

    /// <summary>The draft's working definition.</summary>
    public SuiteDefinition Draft { get; }

    /// <summary>The suite's modality.</summary>
    public string Modality { get; }

    /// <summary>The dialog heading.</summary>
    public string Title => "Try This Draft On Unit";

    /// <summary>The line under the heading: what a trial run is.</summary>
    public string Description =>
        $"Pick the {Modality} unit to try the draft on. The testing dialog opens on the draft as it is now, with that unit's make, model and attributes. Nothing is saved.";

    /// <summary>The units that match the search, shown in the list.</summary>
    public ObservableCollection<TryDraftUnitRow> Rows { get; } = new();

    /// <summary>The words to look for in a unit's site, make, model and serial number.</summary>
    [ObservableProperty] private string _searchText = string.Empty;

    /// <summary>The unit chosen in the list; Start Trial Run needs one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedUnit), nameof(HasNoSelection))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private TryDraftUnitRow? _selectedRow;

    /// <summary>True until a unit is chosen: the dialog then says why Start Trial Run is not available.</summary>
    public bool HasNoSelection => SelectedRow is null;

    /// <summary>The chosen unit, or null when none is chosen.</summary>
    public Units? SelectedUnit => SelectedRow?.Unit;

    /// <summary>The note about the draft's problems; empty when it has none.</summary>
    public string ProblemsNote { get; }

    /// <summary>True when <see cref="ProblemsNote"/> has text.</summary>
    public bool HasProblemsNote => ProblemsNote.Length > 0;

    /// <summary>True when there is no unit of the modality to list (or none matches the search).</summary>
    public bool IsEmpty => Rows.Count == 0;

    /// <summary>What an empty list says.</summary>
    public string EmptyText => _all.Count == 0 ? $"There is no {Modality} unit yet." : "No unit matches the search.";

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        var words = (SearchText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var keep = SelectedRow;
        Rows.Clear();
        foreach (var row in _all.Where(r => words.All(w => r.SearchText.Contains(w, StringComparison.OrdinalIgnoreCase)))) Rows.Add(row);
        SelectedRow = keep is not null && Rows.Contains(keep) ? keep : null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }

    private bool CanStart() => SelectedRow is not null;

    /// <summary>Start Trial Run: closes the dialog with <see cref="SelectedUnit"/> chosen; the draft page then opens the testing dialog.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start() => _dialog.Close(this, new CloseDialogOptions { Success = true });

    /// <summary>Closes the dialog without a trial run.</summary>
    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
