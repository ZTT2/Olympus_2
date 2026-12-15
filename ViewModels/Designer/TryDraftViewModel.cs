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

    /// <summary>When the unit was last tested ("Never tested" when it has no test); the list puts recently tested units first.</summary>
    public string LastTested => Unit.LastTested is { } d ? d.ToString("d MMM yyyy") : "Never tested";

    /// <summary>The serial number, or a dash when the unit has none.</summary>
    public string Serial => Show(Unit.SerialNumber);

    /// <summary>The row's first line: make, model and serial number.</summary>
    public string Heading => $"{Make} {Model} · {Serial}";

    /// <summary>The row's second line: the site and when the unit was last tested.</summary>
    public string Detail => Site.Length > 0 ? $"{Site} · {LastTested}" : LastTested;

    /// <summary>The text the search box looks in: site, make, model and serial number.</summary>
    public string SearchText => $"{Site} {Unit.Make} {Unit.Model} {Unit.SerialNumber}";

    private static string Show(string? value) => value.TextOr("-");
}

/// <summary>
/// The unit picker behind Try draft on unit: lists the units of the suite's modality, recently tested first (searchable by site,
/// make, model and serial number, with a site scope chip), notes how many problems the draft has, and lets the administrator
/// start a trial run on the chosen unit. It opens as a side sheet in the designer frame (TST-09; <see cref="SuiteDraftViewModel.Trying"/>),
/// or as a dialog with a <see cref="DialogManager"/>. It only picks the unit; <see cref="SuiteDraftViewModel.BuildTrialDialog"/> opens
/// the testing dialog in trial mode.
/// </summary>
public sealed partial class TryDraftViewModel : ViewModelBase
{
    /// <summary>The filter bar key of the site scope chip.</summary>
    public const string SiteKey = "Site";

    private readonly DialogManager? _dialog;
    private readonly Action<bool>? _close;
    private readonly List<TryDraftUnitRow> _all = new();
    private readonly SiteGroupFilter _groups;
    private string _barSearch = string.Empty;

    /// <summary>Creates the picker as a dialog for a draft's working definition and the suite's modality.</summary>
    public TryDraftViewModel(DialogManager dialog, SuiteDefinition draft, string modality, IReadOnlyCollection<SuiteProblem>? problems = null)
        : this(null, dialog, draft, modality, problems)
    {
    }

    /// <summary>Creates the picker as a side sheet; <paramref name="close"/> runs with true on Start trial run and false on Cancel.</summary>
    public TryDraftViewModel(Action<bool> close, SuiteDefinition draft, string modality, IReadOnlyCollection<SuiteProblem>? problems = null)
        : this(close, null, draft, modality, problems)
    {
    }

    /// <param name="close">The side sheet's close callback, or null for a dialog.</param>
    /// <param name="dialog">The dialog manager that shows this dialog, or null for a side sheet.</param>
    /// <param name="draft">The draft's working definition, including unsaved edits.</param>
    /// <param name="modality">The suite's modality; only units of it are listed.</param>
    /// <param name="problems">The draft's current problems for the note; null checks the definition on its own.</param>
    private TryDraftViewModel(Action<bool>? close, DialogManager? dialog, SuiteDefinition draft, string modality, IReadOnlyCollection<SuiteProblem>? problems)
    {
        _close = close;
        _dialog = dialog;
        Draft = draft;
        Modality = Modalities.Normalize(modality) ?? modality ?? string.Empty;
        problems ??= SuiteValidator.Validate(draft, null, null, Modality, null, SuiteManager.StepImageExists);
        var errors = problems.Count(p => p.IsError);
        var warnings = problems.Count(p => p.Severity == ProblemSeverity.Warning);
        ProblemsNote = errors == 0 && warnings == 0 ? string.Empty
            : $"This draft has {errors.Plural("error")} and {warnings.Plural("warning")}. The trial run still opens; a test with a problem shows as incomplete.";

        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
        foreach (var unit in EquipmentManager.GetUnits().Where(u => Modalities.Normalize(u.Modality) == Modality))
            _all.Add(new TryDraftUnitRow(unit, unit.SiteID is { } id && sites.TryGetValue(id, out var name) ? name : string.Empty));
        // Recently tested units first (the ones a physicist is most likely to try a draft on), then by name.
        _all.Sort((a, b) =>
        {
            var byDate = Nullable.Compare(b.Unit.LastTested, a.Unit.LastTested);
            return byDate != 0 ? byDate : string.Compare(a.SearchText, b.SearchText, StringComparison.OrdinalIgnoreCase);
        });
        Filters.AddChoice(SiteKey, "Site", _all.Select(r => r.Site).Where(n => n.Length > 0).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
        _groups = new SiteGroupFilter(Filters);
        _groups.Refresh();
        Filters.Changed += (_, _) =>
        {
            // The bar's search drives SearchText only when it changed, so a chip change keeps a search typed elsewhere.
            if (Filters.Search != _barSearch) SearchText = _barSearch = Filters.Search;
            else ApplyFilter();
        };
        ApplyFilter();
    }

    /// <summary>The draft's working definition.</summary>
    public SuiteDefinition Draft { get; }

    /// <summary>The suite's modality.</summary>
    public string Modality { get; }

    /// <summary>The dialog heading.</summary>
    public string Title => "Try This Draft On Unit";

    /// <summary>The side sheet's title.</summary>
    public string SheetTitle => $"Try this draft on a {Modality} unit";

    /// <summary>The search box and the site scope chip (S8: all sites, or one site).</summary>
    public FilterBarState Filters { get; } = new();

    /// <summary>The scope the list shows: "All sites" or the chosen site.</summary>
    public string ScopeText => Filters.ValueOf(SiteKey) is { Length: > 0 } site ? site : _groups.Chosen ?? "All sites";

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
    public string EmptyText => _all.Count == 0 ? $"There is no {Modality} unit yet." : "No unit matches the search and site.";

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        var words = (SearchText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var keep = SelectedRow;
        Rows.Clear();
        var site = Filters.ValueOf(SiteKey);
        var query = Filters.Query;
        foreach (var row in _all.Where(r => (string.IsNullOrEmpty(site) || r.Site == site) && _groups.Keep(query, r.Unit.SiteID)
                     && words.All(w => r.SearchText.Contains(w, StringComparison.OrdinalIgnoreCase)))) Rows.Add(row);
        SelectedRow = keep is not null && Rows.Contains(keep) ? keep : null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(ScopeText));
    }

    private bool CanStart() => SelectedRow is not null;

    /// <summary>Start Trial Run: closes the dialog with <see cref="SelectedUnit"/> chosen; the draft page then opens the testing dialog.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start() => Close(true);

    /// <summary>Closes the picker without a trial run.</summary>
    [RelayCommand]
    private void Cancel() => Close(false);

    private void Close(bool start)
    {
        if (_close is { } close) close(start);
        else _dialog?.Close(this, new CloseDialogOptions { Success = start });
    }
}
