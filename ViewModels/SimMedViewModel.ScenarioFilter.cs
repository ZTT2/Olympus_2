using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// Prepare's scenario list as a standard list (SMD-07): a filter bar (search over name and brief, Built-in and Mine, System) over the list,
/// and each row's own actions at its end: Start, Edit (or Edit a Copy) and ⋯ Export and Delete. A row action chooses the row first,
/// then runs the list's command on it.
/// </summary>
public sealed partial class SimMedViewModel
{
    public const string BuiltInChip = "BuiltIn", MineChip = "Mine", SystemChip = "System";

    /// <summary>The body systems the System chip offers, in its order.</summary>
    public const string Trauma = "Trauma", Cardiac = "Cardiac", Airway = "Airway";

    /// <summary>The filter bar over the scenario list.</summary>
    public FilterBarState ScenarioFilters { get; } = new() { SearchKey = "ScenarioSearch" };

    /// <summary>The scenarios the filter keeps, in list order.</summary>
    public BulkObservableCollection<ScenarioItem> ShownScenarios { get; } = [];

    private void SetUpScenarioFilters()
    {
        ScenarioFilters.AddToggle(BuiltInChip, "Built-in");
        ScenarioFilters.AddToggle(MineChip, "Mine");
        ScenarioFilters.AddChoice(SystemChip, "System", [Trauma, Cardiac, Airway]);
        ScenarioFilters.Changed += (_, _) => ApplyScenarioFilter();
        ScenarioItems.CollectionChanged += (_, _) => ApplyScenarioFilter();
    }

    private void ApplyScenarioFilter()
    {
        var me = GlobalConfig.currentUser?.UserId;
        var terms = ScenarioFilters.Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var shown = ScenarioItems
            .Where(i => Keeps(i, terms, ScenarioFilters.IsOn(BuiltInChip), ScenarioFilters.IsOn(MineChip), me)
                        && (ScenarioFilters.ValueOf(SystemChip) is not { } system || SystemsOf(i.Scenario).Contains(system)))
            .ToList();
        ShownScenarios.ReplaceAll(shown);
        ScenarioFilters.ResultText = shown.Count == ScenarioItems.Count ? null : $"{shown.Count} of {ScenarioItems.Count}";
    }

    /// <summary>Every word in the name or brief; Built-in keeps the built-in ones, Mine the account's own (both: either).</summary>
    internal static bool Keeps(ScenarioItem item, string[] terms, bool builtIn, bool mine, int? me)
    {
        if (builtIn || mine)
        {
            var isBuiltIn = item.Saved is null;
            var isMine = item.Saved is { } s && me is { } id && s.OwnerUserId == id;
            if (!(builtIn && isBuiltIn) && !(mine && isMine)) return false;
        }
        var text = item.Name + " " + item.Brief;
        return terms.All(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The body systems a scenario exercises, read from what its phases do to the patient (scenarios have no system field):
    /// Trauma for a bleed, an injury, a haemothorax or a tension pneumothorax; Cardiac for a STEMI, a massive
    /// PE, hyperkalaemia or a rhythm on arrival (a later arrest alone does not make a trauma scenario cardiac); Airway for
    /// laryngospasm or anaphylaxis.
    /// </summary>
    internal static IReadOnlyList<string> SystemsOf(Scenario scenario)
    {
        var entries = scenario.Phases.Select(p => p.OnEntry).ToList();
        var complications = entries.SelectMany(e => e.Complications ?? []).ToHashSet();
        var systems = new List<string>();
        if (entries.Any(e => e.Bleeds is { Count: > 0 } || e.Injuries is { Count: > 0 })
            || complications.Contains(ComplicationKind.Haemothorax) || complications.Contains(ComplicationKind.TensionPneumothorax))
            systems.Add(Trauma);
        if (entries.FirstOrDefault()?.Rhythm is not null
            || complications.Overlaps([ComplicationKind.InferiorStemi, ComplicationKind.MassivePulmonaryEmbolism, ComplicationKind.Hyperkalaemia]))
            systems.Add(Cardiac);
        if (complications.Overlaps([ComplicationKind.Laryngospasm, ComplicationKind.Anaphylaxis])) systems.Add(Airway);
        return systems;
    }

    private bool Choose(ScenarioItem? item)
    {
        if (item is null) return false;
        SelectedScenarioItem = item;
        return ReferenceEquals(SelectedScenarioItem, item);
    }

    /// <summary>A row's Start: chooses it and starts it.</summary>
    [RelayCommand]
    private void StartScenarioRow(ScenarioItem? item)
    {
        if (Choose(item)) StartScenarioCommand.Execute(null);
    }

    /// <summary>A row's Edit: the scenario itself when the account may change it, else a copy.</summary>
    [RelayCommand]
    private void EditScenarioRow(ScenarioItem? item)
    {
        if (!Choose(item)) return;
        if (item!.CanEdit) EditScenarioCommand.Execute(null);
        else CopyScenarioCommand.Execute(null);
    }

    [RelayCommand]
    private void CopyScenarioRow(ScenarioItem? item)
    {
        if (Choose(item)) CopyScenarioCommand.Execute(null);
    }

    [RelayCommand]
    private void ExportScenarioRow(ScenarioItem? item)
    {
        if (Choose(item)) ExportScenarioCommand.Execute(null);
    }

    [RelayCommand]
    private void DeleteScenarioRow(ScenarioItem? item)
    {
        if (Choose(item)) DeleteScenarioCommand.Execute(null);
    }
}
