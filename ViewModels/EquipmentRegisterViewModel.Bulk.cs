using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The unit register's bulk changes (EQM-05): Set Primary Physicist, Set Test Interval and Set Service Status on the selected units,
/// Select all shown (EQM.03: every unit the filters show, <see cref="GroupedRows.SelectAll{T}"/>) and Undo (EQM.04) through the
/// shared bulk edit and undo journal (<see cref="BulkEdit{TKey}"/>, <see cref="UndoJournal"/>).
/// </summary>
public sealed partial class EquipmentRegisterViewModel
{
    /// <summary>Set primary physicist's names (bulk bar).</summary>
    public ObservableCollection<RegisterChoice> PhysicistChoices { get; } = new();

    /// <summary>Set test interval's choices (bulk bar).</summary>
    public ObservableCollection<RegisterChoice> IntervalChoices { get; } = new();

    /// <summary>Set service status's choices (bulk bar): In service and Out of service.</summary>
    public ObservableCollection<RegisterChoice> ServiceChoices { get; } = new();

    private void UpdateBulkChoices(IReadOnlyList<string> physicists)
    {
        if (PhysicistChoices.Count == 0 || !PhysicistChoices.Skip(1).Select(c => c.Label).SequenceEqual(physicists))
        {
            PhysicistChoices.Clear();
            PhysicistChoices.Add(new RegisterChoice(EquipmentRegisterRow.NoPhysicist, new RelayCommand(() => SetPhysicist(null))));
            foreach (var name in physicists)
                PhysicistChoices.Add(new RegisterChoice(name, new RelayCommand(() => SetPhysicist(name))));
            if (EditsInList) RebuildColumns();   // the physicist drop-downs list the new names
        }

        if (IntervalChoices.Count == 0)
        {
            IntervalChoices.Add(new RegisterChoice(StandardIntervalLabel, new RelayCommand(() => SetInterval(null))));
            foreach (var months in TestSchedule.StandardIntervals)
                IntervalChoices.Add(new RegisterChoice(TestSchedule.IntervalText(months), new RelayCommand(() => SetInterval(months))));
        }

        if (ServiceChoices.Count == 0)
            foreach (var status in new[] { UnitServiceStatus.InService, UnitServiceStatus.OutOfService })
                ServiceChoices.Add(new RegisterChoice(status, new RelayCommand(() => SetServiceStatus(status))));
    }

    /// <summary>Assign to Site Group…: the sites of the selected units, ticked in the dialog that also takes more sites.</summary>
    [RelayCommand]
    private void AssignToGroup()
    {
        var sites = SelectedRows.Select(r => r.SiteId).Where(id => id > 0).ToHashSet();
        if (CanEdit && sites.Count > 0) _host.AssignSites(sites);
    }

    private IReadOnlyList<int> SelectedIds() => SelectedRows.Select(r => r.UnitId).Where(id => id > 0).ToList();

    /// <summary>Sets the selected units' Primary physicist (null clears it).</summary>
    public void SetPhysicist(string? name) => SetPhysicistOf(SelectedIds(), name);

    /// <summary>Sets the selected units' own test interval (null: the modality's standard interval).</summary>
    public void SetInterval(int? months) => SetIntervalOf(SelectedIds(), months);

    /// <summary>Sets the selected units' service status (retired units are left alone).</summary>
    public void SetServiceStatus(string status)
    {
        var ids = SelectedIds();
        if (!CanEdit || ids.Count == 0) return;
        var edit = Edit("Set service status", EquipmentManager.ServiceStatusColumn);
        _host.BulkChange(edit.Title, $"Set {{0}} to {status}", () => EquipmentManager.SetUnitsServiceStatus(ids, status, edit.Before), edit);
    }

    private void SetPhysicistOf(IReadOnlyList<int> ids, string? name)
    {
        if (!CanEdit || ids.Count == 0) return;
        var edit = Edit("Set primary physicist", EquipmentManager.OwnerColumn);
        _host.BulkChange(edit.Title, name is null ? "Cleared the primary physicist of {0}" : $"Set the primary physicist of {{0}} to {name}",
            () => EquipmentManager.SetUnitsPrimaryPhysicist(ids, name, edit.Before), edit);
    }

    private void SetIntervalOf(IReadOnlyList<int> ids, int? months)
    {
        if (!CanEdit || ids.Count == 0) return;
        var edit = Edit("Set test interval", EquipmentManager.IntervalColumn);
        _host.BulkChange(edit.Title, $"Set the test interval of {{0}} to {(months is null ? "the modality's standard" : TestSchedule.IntervalText(months))}",
            () => EquipmentManager.SetUnitsTestInterval(ids, months, edit.Before), edit);
    }

    /// <summary>Sets one unit's room (editing in the list, EQM.14).</summary>
    private void SetRoom(EquipmentRegisterRow row, string room) => SetRoomOf([row.UnitId], room, "Set room");

    /// <summary>Sets the room of several units at once (editing in the list; the data check's Merge, EQM.06).</summary>
    internal void SetRoomOf(IReadOnlyList<int> ids, string room, string title = "Merge rooms")
    {
        if (!CanEdit || ids.Count == 0 || ids.Any(id => id <= 0)) return;
        var edit = Edit(title, EquipmentManager.RoomColumn);
        _host.BulkChange(edit.Title, room.Length == 0 ? "Cleared the room of {0}" : $"Set the room of {{0}} to {room}",
            () => EquipmentManager.SetUnitsRoom(ids, room, edit.Before), edit);
    }

    /// <summary>A bulk edit of one unit column whose Undo writes the earlier values back (<see cref="EquipmentManager.RestoreUnits"/>).</summary>
    private BulkEdit<int> Edit(string title, string column)
    {
        var edit = new BulkEdit<int>(title, before => EquipmentManager.RestoreUnits(column, before));
        LastEdit = edit;
        return edit;
    }

    /// <summary>The last bulk or in-list change (tests read its earlier values); null before the first.</summary>
    public BulkEdit<int>? LastEdit { get; private set; }

    // ------------------------------------------------------------------ select all shown (EQM.03)

    /// <summary>The bulk bar's link: shown while some, not all, of the units the filters keep are selected.</summary>
    public bool CanSelectAllShown => Filters.SelectedCount > 0 && Filters.SelectedCount < _shown.Count;

    public string SelectAllShownText => $"Select all {_shown.Count} shown";

    /// <summary>Selects every unit the filters show (in every group), so a bulk change acts on the whole result.</summary>
    [RelayCommand]
    private void SelectAllShown()
    {
        GroupedRows.SelectAll(Source, Rows);
        OnSelectionChanged();
    }
}
