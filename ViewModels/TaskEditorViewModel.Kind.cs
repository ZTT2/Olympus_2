using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A task kind as the editor's kind switch offers it.</summary>
public sealed record TaskKindChoice(TaskKind Kind, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One unit of the visit's site in the visit's unit checklist; a unit that is due is ticked for a new visit.</summary>
public sealed partial class VisitUnitChoice : ObservableObject
{
    public VisitUnitChoice(int unitId, string label, string? dueText)
    {
        UnitId = unitId;
        Label = label;
        DueText = dueText;
    }

    public int UnitId { get; }
    public string Label { get; }

    /// <summary>"Overdue", "Due soon", or null for a unit that is not due.</summary>
    public string? DueText { get; }
    public bool IsDue => DueText is not null;

    [ObservableProperty] private bool _isChecked;

    /// <summary>Set by the editor: a tick makes the editor dirty.</summary>
    internal Action? Changed { get; set; }

    partial void OnIsCheckedChanged(bool value) => Changed?.Invoke();
}

/// <summary>
/// Task kinds in the editor (BRD-02): Visit, Retest, Test due or Task. A visit lists the units of its site to test (the due
/// ones ticked for a new visit); a retest and a test due are about one unit.
/// </summary>
public partial class TaskEditorViewModel
{
    public IReadOnlyList<TaskKindChoice> KindChoices { get; } = TaskKinds.All.Select(k => new TaskKindChoice(k, TaskKinds.Text(k))).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisit), nameof(KindHint), nameof(CanEditPrepList))]
    private TaskKindChoice? _selectedKind;

    public TaskKind Kind => SelectedKind?.Kind ?? TaskKind.Task;
    public bool IsVisit => Kind == TaskKind.Visit;

    /// <summary>One line under the kind saying what it needs.</summary>
    public string KindHint => Kind switch
    {
        TaskKind.Visit => "A visit to a site. Tick the units to test there.",
        TaskKind.Retest => "A retest of a unit that failed. Choose the unit and its follow-up.",
        TaskKind.TestDue => "A unit's routine test. Choose the unit.",
        TaskKind.Away => "Time the person is away (leave, training). Their capacity on these days is 0.",
        _ => "Any other piece of work."
    };

    /// <summary>The visit's site's units, with the ones the visit covers ticked.</summary>
    public BulkObservableCollection<VisitUnitChoice> VisitUnits { get; } = new();

    public bool HasVisitUnits => VisitUnits.Count > 0;

    /// <summary>"3 of 5 units tested" for a saved visit; null otherwise.</summary>
    public string? VisitProgress => _task.VisitProgressText;

    private HashSet<int>? _visitUnitIds;
    private Dictionary<int, string>? _dueTexts;

    /// <summary>Called once from the constructor: the kind and, for a visit, its units.</summary>
    private void InitKind()
    {
        SelectedKind = KindChoices.FirstOrDefault(c => c.Kind == _task.Kind) ?? KindChoices.First(c => c.Kind == TaskKind.Task);
        if (_task.Kind == TaskKind.Visit)
        {
            if (!IsNew && _task.VisitUnitIds is null) Attempt(() => _task.VisitUnitIds = CalendarTaskRepository.GetVisitUnits(_task.Id));
            _visitUnitIds = _task.VisitUnitIds?.ToHashSet();
        }

        FillVisitUnits();
    }

    partial void OnSelectedKindChanged(TaskKindChoice? value)
    {
        if (_ready) IsDirty = true;
        if (value?.Kind == TaskKind.Visit) FillVisitUnits();
    }

    /// <summary>The chosen site's units for the checklist; the due ones ticked when nothing was chosen yet.</summary>
    private void FillVisitUnits()
    {
        if (!IsVisit || SelectedSite?.Id is not { } siteId)
        {
            VisitUnits.ReplaceAll(Array.Empty<VisitUnitChoice>());
            OnPropertyChanged(nameof(HasVisitUnits));
            return;
        }

        var units = _units.Where(u => u.SiteID == siteId && !u.IsRetired).ToList();
        if (_dueTexts is null)
            Attempt(() => _dueTexts = TestSchedule.GetSchedule(_units.Where(u => !u.IsRetired), EquipmentManager.GetSites(), DateTime.Today)
                .Where(d => d.Unit.id is not null && (d.IsOverdue || d.IsDueSoon))
                .ToDictionary(d => d.Unit.id!.Value, d => d.IsOverdue ? "Overdue" : "Due soon"));
        var due = _dueTexts ?? new Dictionary<int, string>();
        var choices = units
            .OrderBy(u => due.ContainsKey(u.id ?? 0) ? 0 : 1)
            .ThenBy(u => ExportService.UnitLabel(u), StringComparer.CurrentCultureIgnoreCase)
            .Select(u => new VisitUnitChoice(u.id ?? 0, string.IsNullOrWhiteSpace(u.SerialNumber)
                ? ExportService.UnitLabel(u) : $"{ExportService.UnitLabel(u)} · S/N {u.SerialNumber}", due.GetValueOrDefault(u.id ?? 0)))
            .ToList();
        foreach (var choice in choices)
        {
            choice.IsChecked = _visitUnitIds is { } chosen ? chosen.Contains(choice.UnitId) : choice.IsDue;
            choice.Changed = () =>
            {
                _visitUnitIds = VisitUnits.Where(v => v.IsChecked).Select(v => v.UnitId).ToHashSet();
                if (_ready) IsDirty = true;
                if (_ready) ShowBookingWarnings();
            };
        }

        VisitUnits.ReplaceAll(choices);
        OnPropertyChanged(nameof(HasVisitUnits));
    }

    /// <summary>Puts the kind and the visit's units on the task being saved; null when the kind's needs are not met.</summary>
    private string? ApplyKind()
    {
        _task.Kind = Kind;
        if (Kind == TaskKind.Visit)
        {
            if (SelectedSite?.Id is null) return "Choose the site to visit.";
            _task.VisitUnitIds = VisitUnits.Where(v => v.IsChecked).Select(v => v.UnitId).ToList();
        }
        else
        {
            // No longer a visit: its unit list goes. A new task that never was one writes nothing.
            _task.VisitUnitIds = IsNew ? null : new List<int>();
        }

        if (Kind is TaskKind.Retest or TaskKind.TestDue && SelectedUnit?.Id is null) return "Choose the unit to test.";
        return null;
    }

    /// <summary>The kind's own action in the sheet's header (BRD-04): Start Survey for a visit, Start Test for a retest or a test due.</summary>
    public string? WorkText => _task.Kind switch
    {
        TaskKind.Visit when _task.SiteId is not null || SelectedSite?.Id is not null => "Start Survey",
        TaskKind.Retest or TaskKind.TestDue when SelectedUnit?.Id is not null => "Start Test",
        _ => null
    };

    /// <summary>Shown for a saved task of a kind with work, in an app with the Site Workspace.</summary>
    public bool HasWork => WorkText is not null && !IsNew && SiteWorkspaceNavigator.IsAvailable;

    /// <summary>Start Survey or Start Test: the hub opens on the visit's site or the unit and starts the work, with the "From Boards" band.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand(CanExecute = nameof(CanOpenWorkspaceNow))]
    private void StartWork()
    {
        if (SelectedSite?.Id is not { } siteId || WorkText is null) return;
        var request = _task.Kind == TaskKind.Visit ? SiteWorkspaceRequest.Site(siteId)
            : SelectedUnit?.Id is { } unitId ? SiteWorkspaceRequest.Unit(siteId, unitId) : null;
        if (request is null) return;
        SiteWorkspaceNavigator.Open(request with { ReturnLabel = $"Boards · {_task.Name}", BoardTaskId = _task.Id, StartWork = true });
    }

    /// <summary>A name for a new visit or retest left without one: "Visit: Providence Imaging".</summary>
    private string? SuggestedName() => Kind switch
    {
        TaskKind.Visit when SelectedSite?.Id is not null => $"Visit: {SelectedSite.Label}",
        TaskKind.Retest when SelectedUnit?.Id is not null => $"Retest: {SelectedUnit.Label}",
        _ => null
    };
}
