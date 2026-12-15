using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The visit's first step, Choose units (SWS-04; it replaces the Site Visit dialog's plan): every unit of the site in service, the
/// plan's due units first and ticked. Start Visit tests the ticked units in that order; a due unit left unticked is listed as
/// skipped ("Not chosen for this visit"), so the summary says what the visit left out. Choose Units… on the rail comes back here.
/// </summary>
public sealed partial class SiteSurveyViewModel
{
    /// <summary>The skip reason of a due unit left unticked on Choose units.</summary>
    internal const string NotChosenReason = "Not chosen for this visit";

    /// <summary>True on the Choose units step (the unit and finish steps are hidden).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsUnitActions), nameof(CanSkip))]
    private bool _isChoosing;

    /// <summary>The site's units in service, due first, with a tick each.</summary>
    public BulkObservableCollection<SurveyChoiceRow> Choices { get; } = new();

    /// <summary>"4 of 7 units ticked".</summary>
    public string ChosenText => $"{Choices.Count(c => c.IsChosen)} of {Choices.Count.Plural("unit")} ticked";

    /// <summary>Choose Units… (the rail): what was entered is saved, then the ticks come back as the survey has them.</summary>
    [RelayCommand]
    private void ChooseUnits()
    {
        Message = null;
        if (!LeaveEditor()) return;
        ShowChoices();
    }

    private void ShowChoices()
    {
        Editor = null;
        UnitProblem = null;
        IsSkipping = false;
        IsFinishing = false;
        SetCurrent(null);
        List<SurveyChoiceRow> rows = new();
        if (Attempt(() => rows = ReadChoices(), "Could not read the site's units.") is { } failure) Message = failure;
        foreach (var old in Choices) old.PropertyChanged -= OnChoiceChanged;
        foreach (var row in rows) row.PropertyChanged += OnChoiceChanged;
        Choices.ReplaceAll(rows);
        OnPropertyChanged(nameof(ChosenText));
        IsChoosing = true;
        ReadUnitInventory();
    }

    private void OnChoiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SurveyChoiceRow.IsChosen)) OnPropertyChanged(nameof(ChosenText));
    }

    /// <summary>
    /// The choices: the plan's units (most urgent first), then the site's other units in service by name. Ticked: the units the
    /// survey tests now (on the first show: the plan's units and any unit with a draft or a test of the day).
    /// </summary>
    private List<SurveyChoiceRow> ReadChoices()
    {
        var siteId = Site.SiteID ?? 0;
        var units = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId && u.id is not null && !u.IsRetired).ToList();
        var due = TestSchedule.GetSchedule(units, new[] { Site }, Day).Where(d => d.Unit.id is not null).ToDictionary(d => d.Unit.id!.Value);
        var plan = SiteVisit.Plan(siteId, Day).Select(p => p.Unit.id!.Value).ToList();
        var inSurvey = Units.Where(r => r.Item.SkipReason != NotChosenReason).Select(r => r.UnitId).ToHashSet();
        var ordered = plan.Where(id => units.Any(u => u.id == id))
            .Concat(units.OrderBy(u => ExportService.UnitLabel(u), StringComparer.CurrentCultureIgnoreCase).Select(u => u.id!.Value).Where(id => !plan.Contains(id)));
        return ordered.Select(id =>
        {
            var unit = units.First(u => u.id == id);
            return new SurveyChoiceRow(unit, due.GetValueOrDefault(id), plan.Contains(id), inSurvey.Contains(id));
        }).ToList();
    }

    /// <summary>Start Visit (the Choose units step): the ticked units are tested in order, the due units left unticked are skipped.</summary>
    [RelayCommand]
    private void BeginVisit()
    {
        var chosen = Choices.Where(c => c.IsChosen).Select(c => c.UnitId).ToList();
        if (chosen.Count == 0)
        {
            Message = "Tick at least one unit to test on this visit.";
            return;
        }

        foreach (var choice in Choices)
        {
            if (choice.IsChosen)
            {
                if (_skipped.TryGetValue(choice.UnitId, out var reason) && reason == NotChosenReason) _skipped.Remove(choice.UnitId);
            }
            else if (!_skipped.ContainsKey(choice.UnitId)) _skipped[choice.UnitId] = NotChosenReason;
        }

        _order = chosen.Concat(_order.Where(id => !chosen.Contains(id))).ToList();
        IsChoosing = false;
        Message = null;
        Refresh();
        GoToNext(-1);
    }
}

/// <summary>One unit on the Choose units step: its name, where it stands on the schedule, and its tick.</summary>
public sealed partial class SurveyChoiceRow : ObservableObject
{
    public SurveyChoiceRow(Units unit, DueItem? due, bool isDue, bool isChosen)
    {
        Unit = unit;
        Due = due;
        IsDue = isDue;
        _isChosen = isChosen;
    }

    public Units Unit { get; }
    public DueItem? Due { get; }

    /// <summary>On the plan: overdue, never tested or due within the window.</summary>
    public bool IsDue { get; }

    public int UnitId => Unit.id ?? 0;
    public string Label => ExportService.UnitLabel(Unit);

    /// <summary>"Overdue · due 2026-11-02" or the unit's detail line when its due state is unknown.</summary>
    public string DueText => Due is { } d ? $"{d.StateText} · due {d.NextDueDisplay}" : string.Empty;

    [ObservableProperty] private bool _isChosen;
}
