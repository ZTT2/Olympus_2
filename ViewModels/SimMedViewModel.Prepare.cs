using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>What the Prepare workspace shows on its right: the chosen scenario, the scenario editor, or the drug and comorbidity library.</summary>
public enum PrepareMode { Viewer, Editor, Library, Devices }

/// <summary>A scenario in Prepare's list: a built-in one or a saved one, with what the signed-in account may do with it.</summary>
public sealed record ScenarioItem(Scenario Scenario, SavedScenario? Saved, bool CanEdit, bool CanDelete)
{
    public string Name => Scenario.Name;
    public string Brief => Scenario.Brief;
    public string Source => Saved is null ? "Built-in" : string.IsNullOrEmpty(Saved.OwnerName) ? "Saved" : "By " + Saved.OwnerName;

    /// <summary>The row's Edit tooltip: its own editor, or a copy when it is built in or not the account's (SMD-07).</summary>
    public string EditTip => CanEdit ? "Edit this scenario" : "Edit a copy: this scenario is built in or not yours to change";
}

/// <summary>
/// Prepare (D152): the scenario list (built-in and saved), the scenario editor (new, edit, copy, delete), and the library of
/// saved drugs and comorbidities. Built-in scenarios and rows a client account may not change open as copies.
/// </summary>
public sealed partial class SimMedViewModel
{
    public BulkObservableCollection<ScenarioItem> ScenarioItems { get; } = [];
    [ObservableProperty] private ScenarioItem? _selectedScenarioItem;
    [ObservableProperty] private PrepareMode _prepareMode = PrepareMode.Viewer;
    [ObservableProperty] private ScenarioEditor? _editor;
    [ObservableProperty] private DrugEditor? _drugEditor;
    [ObservableProperty] private ComorbidityEditor? _comorbidityEditor;
    [ObservableProperty] private string _prepareMessage = string.Empty;
    public BulkObservableCollection<LibraryRow> LibraryRows { get; } = [];

    public bool IsViewerMode => PrepareMode == PrepareMode.Viewer;
    public bool IsEditorMode => PrepareMode == PrepareMode.Editor;
    public bool IsLibraryMode => PrepareMode == PrepareMode.Library;
    public bool IsDevicesMode => PrepareMode == PrepareMode.Devices;

    /// <summary>The scenario list shows beside the viewer and the editor, not the library or the devices.</summary>
    public bool ShowScenarioList => PrepareMode is PrepareMode.Viewer or PrepareMode.Editor;
    public bool CanEditSelected => SelectedScenarioItem?.CanEdit == true;
    public bool CanDeleteSelected => SelectedScenarioItem?.CanDelete == true;

    private int? _confirmDeleteScenarioId;
    private string? _confirmDeleteLibraryKey;

    partial void OnPrepareModeChanged(PrepareMode value)
    {
        OnPropertyChanged(nameof(IsViewerMode));
        OnPropertyChanged(nameof(IsEditorMode));
        OnPropertyChanged(nameof(IsLibraryMode));
        OnPropertyChanged(nameof(IsDevicesMode));
        OnPropertyChanged(nameof(ShowScenarioList));
    }

    partial void OnSelectedScenarioItemChanged(ScenarioItem? value)
    {
        if (value is not null && !ReferenceEquals(SelectedScenario, value.Scenario)) SelectedScenario = value.Scenario;
        OnPropertyChanged(nameof(CanEditSelected));
        OnPropertyChanged(nameof(CanDeleteSelected));
    }

    /// <summary>The saved scenario row behind the selection, so a run links to it; null for a built-in.</summary>
    private int? SelectedSavedScenarioId => SelectedScenarioItem is { Saved: { } s } item && ReferenceEquals(item.Scenario, SelectedScenario) ? s.Id : null;

    private void RefreshScenarios(int? select = null)
    {
        var me = GlobalConfig.currentUser;
        var items = BuiltInScenarios.All.Select(s => new ScenarioItem(s, null, false, false))
            .Concat(SimMedStore.ScenariosIfAny().Select(s => new ScenarioItem(s.Scenario, s, SimMedAccess.CanEdit(me, s.OwnerUserId), SimMedAccess.CanDelete(me, s.OwnerUserId))))
            .ToList();
        ScenarioItems.ReplaceAll(items);
        SelectedScenarioItem = (select is { } id ? items.FirstOrDefault(i => i.Saved?.Id == id) : null)
                               ?? items.FirstOrDefault(i => ReferenceEquals(i.Scenario, SelectedScenario)) ?? items[0];
    }

    [RelayCommand]
    private void NewScenario() => OpenEditor(new Scenario("New scenario", "", SimPatient.Default, PatientPresets.NormalAdult.Vitals,
        [new ScenarioPhase("Arrival", PhaseEntry.Nothing, [], [])]), 0, true);

    /// <summary>Edits the selected scenario, or a copy when it is built in or not the account's to change.</summary>
    [RelayCommand]
    private void EditScenario()
    {
        if (SelectedScenarioItem is not { } item) return;
        if (item is { CanEdit: true, Saved: { } saved }) OpenEditor(item.Scenario, saved.Id, true);
        else CopyScenario();
    }

    [RelayCommand]
    private void CopyScenario()
    {
        if (SelectedScenarioItem is not { } item) return;
        OpenEditor(item.Scenario with { Name = "Copy of " + item.Scenario.Name }, 0, true);
    }

    private void OpenEditor(Scenario scenario, int savedId, bool canEdit)
    {
        Editor = new ScenarioEditor(scenario, savedId, canEdit);
        PrepareMessage = string.Empty;
        PrepareMode = PrepareMode.Editor;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        Editor = null;
        DrugEditor = null;
        ComorbidityEditor = null;
        PrepareMode = PrepareMode.Viewer;
    }

    [RelayCommand]
    private void SaveScenario()
    {
        if (Editor is not { } editor) return;
        var scenario = editor.Build();
        if (scenario.Problems() is [var first, ..])
        {
            PrepareMessage = first;
            return;
        }

        if (GlobalConfig.currentUser is null)
        {
            PrepareMessage = SimMedAccess.SignInMessage;
            return;
        }

        try
        {
            var id = SimMedStore.Save(new SavedScenario { Id = editor.SavedId, Scenario = scenario });
            Editor = null;
            PrepareMode = PrepareMode.Viewer;
            RefreshScenarios(id);
            PrepareMessage = $"Saved \"{scenario.Name}\".";
        }
        catch (ArgumentException e)
        {
            PrepareMessage = e.Message;
        }
        catch (UnauthorizedAccessException e)
        {
            PrepareMessage = e.Message;
        }
    }

    /// <summary>Deletes the selected saved scenario on the second click; its runs keep their snapshot.</summary>
    [RelayCommand]
    private void DeleteScenario()
    {
        if (SelectedScenarioItem is not { Saved: { } saved, CanDelete: true }) return;
        if (_confirmDeleteScenarioId != saved.Id)
        {
            _confirmDeleteScenarioId = saved.Id;
            PrepareMessage = $"Delete \"{saved.Name}\"? Runs keep their copy of it. Click Delete again to delete it.";
            return;
        }

        _confirmDeleteScenarioId = null;
        try
        {
            SimMedStore.DeleteScenario(saved.Id);
            PrepareMessage = $"Deleted \"{saved.Name}\".";
        }
        catch (UnauthorizedAccessException e)
        {
            PrepareMessage = e.Message;
        }

        RefreshScenarios();
    }

    // ------------------------------------------------------------------ library

    [RelayCommand]
    private void OpenLibrary()
    {
        RefreshLibrary();
        DrugEditor = null;
        ComorbidityEditor = null;
        PrepareMessage = string.Empty;
        PrepareMode = PrepareMode.Library;
        Workspace = SimMedWorkspace.Prepare;   // also from the header's menu
    }

    private void RefreshLibrary()
    {
        var me = GlobalConfig.currentUser;
        static string By(SimMedOwned o) => string.IsNullOrEmpty(o.OwnerName) ? "" : "By " + o.OwnerName;
        LibraryRows.ReplaceAll(
            SimMedStore.DrugsIfAny().Select(d => new LibraryRow(d.Drug.Name, "Drug · " + d.Drug.DrugClass, By(d), SimMedAccess.CanDelete(me, d.OwnerUserId), Drug: d))
                .Concat(SimMedStore.ComorbiditiesIfAny().Select(c => new LibraryRow(c.Comorbidity.Name, "Comorbidity · " + c.Comorbidity.Group, By(c),
                    SimMedAccess.CanDelete(me, c.OwnerUserId), Comorbidity: c))));
    }

    [RelayCommand]
    private void NewDrug()
    {
        ComorbidityEditor = null;
        DrugEditor = new DrugEditor(new SavedDrug { Drug = SimDrugs.Ketamine with { Key = "", Name = "New drug", DrugClass = "Other" } }, true);
    }

    [RelayCommand]
    private void NewComorbidity()
    {
        DrugEditor = null;
        ComorbidityEditor = new ComorbidityEditor(new SavedComorbidity
        {
            Comorbidity = new CustomComorbidity("", "Other", "New comorbidity", "", "", ResponseModifiers.None)
        }, true);
    }

    /// <summary>Opens a library entry: to edit when it is the account's to change, else as a copy.</summary>
    [RelayCommand]
    private void EditLibraryRow(LibraryRow? row)
    {
        var me = GlobalConfig.currentUser;
        if (row?.Drug is { } d)
        {
            ComorbidityEditor = null;
            DrugEditor = SimMedAccess.CanEdit(me, d.OwnerUserId)
                ? new DrugEditor(d, true)
                : new DrugEditor(new SavedDrug { Drug = d.Drug with { Key = "", Name = "Copy of " + d.Drug.Name } }, true);
        }
        else if (row?.Comorbidity is { } c)
        {
            DrugEditor = null;
            ComorbidityEditor = SimMedAccess.CanEdit(me, c.OwnerUserId)
                ? new ComorbidityEditor(c, true)
                : new ComorbidityEditor(new SavedComorbidity { Comorbidity = c.Comorbidity with { Key = "", Name = "Copy of " + c.Comorbidity.Name } }, true);
        }
    }

    [RelayCommand]
    private void SaveLibraryEntry()
    {
        if (GlobalConfig.currentUser is null)
        {
            PrepareMessage = SimMedAccess.SignInMessage;
            return;
        }

        try
        {
            if (DrugEditor is { } de)
            {
                if (de.HasProblem) { PrepareMessage = de.Problem; return; }
                de.Saved.Drug = de.Build();
                SimMedStore.Save(de.Saved);
                PrepareMessage = $"Saved {de.Saved.Drug.Name}. It is in the drug lists now.";
            }
            else if (ComorbidityEditor is { } ce)
            {
                if (ce.HasProblem) { PrepareMessage = ce.Problem; return; }
                ce.Saved.Comorbidity = ce.Build();
                SimMedStore.Save(ce.Saved);
                PrepareMessage = $"Saved {ce.Saved.Comorbidity.Name}. Add it to a patient in the scenario editor.";
            }
            else return;
        }
        catch (ArgumentException e)
        {
            PrepareMessage = e.Message;
            return;
        }
        catch (UnauthorizedAccessException e)
        {
            PrepareMessage = e.Message;
            return;
        }

        DrugEditor = null;
        ComorbidityEditor = null;
        LibraryChanged();
    }

    [RelayCommand]
    private void DeleteLibraryRow(LibraryRow? row)
    {
        if (row is null || !row.CanDelete) return;
        var key = row.Drug?.Drug.Key ?? row.Comorbidity?.Comorbidity.Key;
        if (_confirmDeleteLibraryKey != key)
        {
            _confirmDeleteLibraryKey = key;
            PrepareMessage = $"Delete {row.Name}? Scenarios that use it keep its key but lose its effect. Click Delete again to delete it.";
            return;
        }

        _confirmDeleteLibraryKey = null;
        try
        {
            if (row.Drug is { } d) SimMedStore.DeleteDrug(d.Id);
            else if (row.Comorbidity is { } c) SimMedStore.DeleteComorbidity(c.Id);
            PrepareMessage = $"Deleted {row.Name}.";
        }
        catch (UnauthorizedAccessException e)
        {
            PrepareMessage = e.Message;
        }

        LibraryChanged();
    }

    /// <summary>The library changed: reload it into the drug lists and the editor's pickers.</summary>
    private void LibraryChanged()
    {
        SimMedStore.LoadLibrariesIfAny();
        Drugs = SimDrugs.Everything.Where(d => d.CanBolus).ToList();
        OnPropertyChanged(nameof(Drugs));
        BuildDrugCart();
        foreach (var pump in Pumps) pump.RefreshDrugs();
        BuildComorbidityChips();
        RefreshAssess();
        RefreshLibrary();
    }
}
