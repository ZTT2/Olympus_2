using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The View group of the Input Pages studio (item 31, option 14): each optional panel can be shown or hidden, and the choice is
/// remembered for the signed-in account on this computer (<see cref="StudioPanelsStore"/>). No account (tests): nothing is stored.
/// </summary>
public sealed partial class StudioPanelsViewModel : ObservableObject
{
    private readonly StudioPanelsStore? _store;
    private readonly int? _userId;
    private readonly bool _loading;

    public StudioPanelsViewModel(StudioPanelsStore? store, int? userId)
    {
        _store = store;
        _userId = userId;
        var state = store is not null && userId is { } id ? store.Load(id) : new StudioPanelsState();
        _loading = true;
        PageList = state.PageList; PageTabs = state.PageTabs; LayerBar = state.LayerBar; ModelChips = state.ModelChips;
        LayerLens = state.LayerLens; FormulaBar = state.FormulaBar; TesterPreview = state.TesterPreview; ModelTable = state.ModelTable;
        _loading = false;
    }

    /// <summary>Raised after any panel is shown or hidden.</summary>
    public event Action? Changed;

    /// <summary>The page list at the left.</summary>
    [ObservableProperty] private bool _pageList;

    /// <summary>The page tabs above the grid.</summary>
    [ObservableProperty] private bool _pageTabs;

    /// <summary>The layer bar under the screen title.</summary>
    [ObservableProperty] private bool _layerBar;

    /// <summary>The model chips on the cells.</summary>
    [ObservableProperty] private bool _modelChips;

    /// <summary>The layer lens: cells the layer on view changes are marked.</summary>
    [ObservableProperty] private bool _layerLens;

    /// <summary>The formula bar above the grid.</summary>
    [ObservableProperty] private bool _formulaBar;

    /// <summary>The page as the tester sees it, with sample values.</summary>
    [ObservableProperty] private bool _testerPreview;

    /// <summary>The make and model table under the grid.</summary>
    [ObservableProperty] private bool _modelTable;

    partial void OnPageListChanged(bool value) => Save();
    partial void OnPageTabsChanged(bool value) => Save();
    partial void OnLayerBarChanged(bool value) => Save();
    partial void OnModelChipsChanged(bool value) => Save();
    partial void OnLayerLensChanged(bool value) => Save();
    partial void OnFormulaBarChanged(bool value) => Save();
    partial void OnTesterPreviewChanged(bool value) => Save();
    partial void OnModelTableChanged(bool value) => Save();

    private void Save()
    {
        if (_loading) return;
        if (_store is not null && _userId is { } id)
            _store.Save(id, new StudioPanelsState
            {
                PageList = PageList, PageTabs = PageTabs, LayerBar = LayerBar, ModelChips = ModelChips, LayerLens = LayerLens,
                FormulaBar = FormulaBar, TesterPreview = TesterPreview, ModelTable = ModelTable
            });
        Changed?.Invoke();
    }
}
