using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One unit in the list of the units a finding touches, with its tick.</summary>
public sealed partial class FindingUnit : ObservableObject
{
    public FindingUnit(Units unit, string siteName, bool alreadyOpen)
    {
        Unit = unit;
        SiteName = siteName;
        AlreadyOpen = alreadyOpen;
    }

    public Units Unit { get; }
    public string SiteName { get; }

    /// <summary>The unit already has an open follow-up for this finding: it can't be ticked again.</summary>
    public bool AlreadyOpen { get; }

    public bool CanTick => !AlreadyOpen;
    public string Label => Units.LabelWithSerial(Unit);

    public string Place => string.Join(" · ", new[] { Unit.Modality, SiteName, string.IsNullOrWhiteSpace(Unit.Room) ? null : $"Room {Unit.Room.Trim()}" }
        .Where(t => !string.IsNullOrWhiteSpace(t)));

    [ObservableProperty] private bool _isTicked;

    internal bool Matches(string search) => search.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .All(word => $"{Label} {Place}".Contains(word, StringComparison.CurrentCultureIgnoreCase));
}

/// <summary>
/// One finding for several units (Q21): what was found, its severity and who fixes it, then a tick for each unit it touches. *Create 3
/// follow-ups* opens one follow-up per unit in one write; each is told, assigned and resolved on its own.
/// </summary>
public sealed partial class SharedFindingViewModel : ViewModelBase
{
    public const string AllSites = "All sites", AllModalities = "All modalities";

    private readonly DialogManager _dialog;
    private readonly TestIssue? _source;
    private readonly List<FindingUnit> _all;

    /// <summary>With <paramref name="source"/>, the follow-up the finding was first raised on; without it, a finding of its own.</summary>
    public SharedFindingViewModel(DialogManager dialog, SitesAndUnits data, TestIssue? source = null, IEnumerable<int>? openUnitIds = null, int? siteId = null)
    {
        _dialog = dialog;
        _source = source;
        var open = (openUnitIds ?? Array.Empty<int>()).ToHashSet();
        var first = source is null ? null : data.Units.FirstOrDefault(u => u.id == source.UnitId);
        _all = data.Units.Where(u => u.id is not null && u.id != source?.UnitId && !u.IsRetired)
            .Select(u => new FindingUnit(u, data.SiteName(u.SiteID), open.Contains(u.id!.Value)))
            .OrderBy(u => u.SiteName, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.Unit.Modality).ThenBy(u => u.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        foreach (var unit in _all) unit.PropertyChanged += OnUnitChanged;
        SourceText = first is null ? null : $"First found on {Units.LabelWithSerial(first)}, {data.SiteName(first.SiteID)}";
        SiteChoices = _all.Select(u => u.SiteName).Where(n => n.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).Prepend(AllSites).ToList();
        ModalityChoices = _all.Select(u => u.Unit.Modality).OfType<string>().Where(m => m.Length > 0).Distinct().Order().Prepend(AllModalities).ToList();
        var site = data.SiteName(first?.SiteID ?? siteId);
        _site = SiteChoices.Contains(site) ? site : AllSites;
        _modality = first?.Modality is { } modality && _all.Any(u => u.Unit.Modality == modality && (Site == AllSites || u.SiteName == Site)) ? modality : AllModalities;
        _title = source?.TestName ?? string.Empty;
        _severity = source?.Severity ?? TestIssues.Major;
        _responsible = source?.Responsible;
        GroupChoice.Changed += Filter;
        Filter();
    }

    public string Lead => _source is null
        ? "Say what was found and tick every unit it touches. Each unit gets a follow-up of its own."
        : "Tick the other units with the same fault. Each gets a follow-up of its own, linked to this one.";

    public string? SourceText { get; }

    public IReadOnlyList<string> Severities => TestIssues.Severities;
    public IReadOnlyList<string> SiteChoices { get; }
    public IReadOnlyList<string> ModalityChoices { get; }

    /// <summary>Shows only the units of one site group, and of the groups in it.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CreateCommand))] private string _title;
    [ObservableProperty] private string _severity;
    [ObservableProperty] private string? _responsible;
    [ObservableProperty] private string _site;
    [ObservableProperty] private string _modality;
    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The units the filters show (a ticked unit stays ticked when a filter hides it, and is counted).</summary>
    public ObservableCollection<FindingUnit> Shown { get; } = new();

    public bool HasNoUnits => Shown.Count == 0;

    public int TickedCount => _all.Count(u => u.IsTicked);

    /// <summary>"Create 3 follow-ups".</summary>
    public string CreateText => TickedCount == 0 ? "Create follow-ups" : $"Create {TickedCount.Plural("follow-up")}";

    /// <summary>"3 of 8 units ticked", and how many of them the filters hide.</summary>
    public string TickedText
    {
        get
        {
            var hidden = _all.Count(u => u.IsTicked && !Shown.Contains(u));
            return $"{TickedCount} of {_all.Count.Plural("unit")} ticked" + (hidden > 0 ? $", {hidden} not shown by the filters" : "");
        }
    }

    partial void OnSiteChanged(string value) => Filter();
    partial void OnModalityChanged(string value) => Filter();
    partial void OnSearchChanged(string value) => Filter();

    private void Filter()
    {
        Shown.Clear();
        foreach (var unit in _all.Where(u => GroupChoice.Keep(u.Unit.SiteID) && (Site == AllSites || u.SiteName == Site) && (Modality == AllModalities || u.Unit.Modality == Modality) && u.Matches(Search ?? "")))
            Shown.Add(unit);
        OnPropertyChanged(nameof(HasNoUnits));
        OnPropertyChanged(nameof(TickedText));
    }

    private void OnUnitChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(TickedCount));
        OnPropertyChanged(nameof(TickedText));
        OnPropertyChanged(nameof(CreateText));
        CreateCommand.NotifyCanExecuteChanged();
    }

    /// <summary>*Tick All Shown*: every unit the filters show that can be ticked.</summary>
    [RelayCommand]
    private void TickShown()
    {
        foreach (var unit in Shown.Where(u => u.CanTick)) unit.IsTicked = true;
    }

    [RelayCommand]
    private void ClearTicks()
    {
        foreach (var unit in _all) unit.IsTicked = false;
    }

    /// <summary>The follow-ups Create made.</summary>
    public IReadOnlyList<int> Created { get; private set; } = Array.Empty<int>();

    private bool CanCreate => TickedCount > 0 && !string.IsNullOrWhiteSpace(Title);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        var finding = new SharedFinding(Title, Severity, Responsible, _source?.Track.DueDate);
        var units = _all.Where(u => u.IsTicked).Select(u => u.Unit.id!.Value).ToList();
        ValidationMessage = Attempt(() => Created = TestIssues.OpenForUnits(finding, units, _source?.Id, DateTime.UtcNow), "The follow-ups could not be created.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog for <paramref name="source"/> (read again here), or for a new finding. Throws when the units can't be read (the caller's Attempt shows it).</summary>
    internal static void Open(DialogManager dialog, int? source, int? siteId, Action<SharedFindingViewModel> created)
    {
        dialog.Register<Views.SharedFindingView, SharedFindingViewModel>();
        var issue = source is { } id
            ? TestIssues.GetByIds(new[] { id }).FirstOrDefault() ?? throw new InvalidOperationException("That follow-up no longer exists.")
            : null;
        var open = TestIssues.WithFinding(issue?.FindingKey).Where(i => i.IsOpen).Select(i => i.UnitId);
        var finding = new SharedFindingViewModel(dialog, SitesAndUnits.Read(), issue, open, siteId);
        finding.GroupChoice.Use(HealthSystemTree.Read());
        dialog.CreateDialog(finding).WithSuccessCallback(created).Dismissible().Show();
    }
}
