using System;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// Prepare's scenario list as a standard list (SMD-07): a filter bar (search over name and brief, Built-in and Mine) over the list,
/// and each row's own actions at its end: Start, Edit (or Edit a Copy) and ⋯ Export and Delete. A row action chooses the row first,
/// then runs the list's command on it.
/// </summary>
public sealed partial class SimMedViewModel
{
    public const string BuiltInChip = "BuiltIn", MineChip = "Mine";

    /// <summary>The filter bar over the scenario list.</summary>
    public FilterBarState ScenarioFilters { get; } = new() { SearchKey = "ScenarioSearch" };

    /// <summary>The scenarios the filter keeps, in list order.</summary>
    public BulkObservableCollection<ScenarioItem> ShownScenarios { get; } = [];

    private void SetUpScenarioFilters()
    {
        ScenarioFilters.AddToggle(BuiltInChip, "Built-in");
        ScenarioFilters.AddToggle(MineChip, "Mine");
        ScenarioFilters.Changed += (_, _) => ApplyScenarioFilter();
        ScenarioItems.CollectionChanged += (_, _) => ApplyScenarioFilter();
    }

    private void ApplyScenarioFilter()
    {
        var me = GlobalConfig.currentUser?.UserId;
        var terms = ScenarioFilters.Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var shown = ScenarioItems.Where(i => Keeps(i, terms, ScenarioFilters.IsOn(BuiltInChip), ScenarioFilters.IsOn(MineChip), me)).ToList();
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
