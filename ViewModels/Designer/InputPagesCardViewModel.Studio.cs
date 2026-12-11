using System;
using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Input Pages screen as the studio (item 31): the grid of the selected page with its Properties panel, the page tabs and tree, the
/// layer bar with Add Layer and Edit Layer always on view.
/// </summary>
public partial class InputPagesCardViewModel
{
    private PageStudioViewModel? _studio;
    private bool _layersHooked;

    /// <summary>The grid of the selected page; built on first use.</summary>
    public PageStudioViewModel Studio
    {
        get
        {
            if (_studio is not null) return _studio;
            _studio = new PageStudioViewModel(WriteFromStudio) { Definition = () => _definition, Panels = Panels };
            if (_layers is not null && _baseScope is not null)
                _studio.ModelValues = new LayerModelValues(_layers, () => Scope, id => _baseScope.BasePage(id), (id, page) => _baseScope.Write(id, page), OnModelValueWritten);
            HookLayers();
            _studio.Load(SelectedPage?.Page, Scope?.IsLayer == true);
            return _studio;
        }
    }

    private StudioPanelsViewModel? _panels;

    /// <summary>
    /// The studio's View toggles, remembered for the signed-in account (<see cref="Services.StudioPanelsStore"/>). Tests set their own.
    /// </summary>
    public StudioPanelsViewModel Panels
    {
        get
        {
            if (_panels is null)
            {
                _panels = new StudioPanelsViewModel(Data.GlobalConfig.currentUser is null ? null : Services.StudioPanelsStore.Default,
                    Data.GlobalConfig.currentUser?.UserId);
                _panels.Changed += OnPanelsChanged;
            }
            return _panels;
        }
        set
        {
            if (_panels is not null) _panels.Changed -= OnPanelsChanged;
            _panels = value;
            _panels.Changed += OnPanelsChanged;
            if (_studio is not null) _studio.Panels = value;
            OnPropertyChanged();
            OnPanelsChanged();
        }
    }

    private void OnPanelsChanged() => OnPropertyChanged(nameof(ShowPageTabs));

    /// <summary>True when the page tabs show (View › Page Tabs, and there are pages).</summary>
    public bool ShowPageTabs => !HasNoPages && Panels.PageTabs;

    /// <summary>The override layers (the layer bar's Add Layer form binds to its make, model and Applies To); null without layers support.</summary>
    public ScopeViewModel? Layers => _layers;

    /// <summary>True when the card can add layers.</summary>
    public bool CanAddLayers => _layers is { CanEdit: true };

    /// <summary>True when the grid shows (a page is selected and the form editor is closed).</summary>
    public bool ShowStudio => SelectedRow is not null && Editor is null;

    private string? WriteFromStudio(string id, SuitePage edited)
    {
        if (Scope is null) return "No scope.";
        try { Scope.Write(id, edited); }
        catch (UnauthorizedAccessException ex)
        {
            _layers?.ForgetResolved();
            return ex.Message;
        }
        Notice = string.Empty;
        if (_refreshTimer is null) { Refresh(); return null; }
        _refreshPending = true;
        _refreshTimer.Start(SuiteDraftViewModel.ValidationDelay);
        return null;
    }

    /// <summary>The page on view moved (selection, scope or a refresh): the grid follows.</summary>
    private void SyncStudio()
    {
        _studio?.Load(SelectedPage?.Page, Scope?.IsLayer == true, !_quietStudio);
        OnPropertyChanged(nameof(ShowStudio));
    }

    private bool _quietStudio;

    /// <summary>A make or model value was written: the list and the grid catch up, the panel being typed in stays as it is.</summary>
    private void OnModelValueWritten()
    {
        _quietStudio = true;
        try
        {
            _layers?.ForgetResolved();
            Refresh();
            if (_studio is { } studio) studio.ModelValues?.Mark(studio);
        }
        finally { _quietStudio = false; }
    }

    private void HookLayers()
    {
        if (_layersHooked || _layers is null) return;
        _layersHooked = true;
        _layers.Layers.CollectionChanged += OnLayersChanged;
    }

    private void OnLayersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var keep = SelectedScopeChoice?.Layer;
        var added = e.Action == NotifyCollectionChangedAction.Add ? e.NewItems?.OfType<OverrideLayer>().FirstOrDefault() : null;
        ScopeChoices.Clear();
        ScopeChoices.Add(new ScopeChoice("Base suite", null));
        foreach (var layer in _layers!.Layers) ScopeChoices.Add(new ScopeChoice(LayerName(layer), layer));
        var target = added ?? keep;
        SelectedScopeChoice = ScopeChoices.FirstOrDefault(c => ReferenceEquals(c.Layer, target)) ?? ScopeChoices[0];
        EditLayerCommand.NotifyCanExecuteChanged();
    }

    /// <summary>"GE HealthCare" (every model) or "Siemens Healthineers / Ysio Max".</summary>
    public static string LayerName(OverrideLayer layer) =>
        string.IsNullOrWhiteSpace(layer.Model) ? layer.Make : layer.Make + " / " + layer.Model;

    // ---------------------------------------------------------------- Add Layer and Edit Layer

    /// <summary>True while the Add Layer form is open.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLayerFormOpen))] private bool _isAddingLayer;

    /// <summary>True while the Edit Layer form is open.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLayerFormOpen))] private bool _isEditingLayer;

    public bool IsLayerFormOpen => IsAddingLayer || IsEditingLayer;

    /// <summary>The make typed in the Edit Layer form.</summary>
    [ObservableProperty] private string _editLayerMake = string.Empty;

    /// <summary>The model typed in the Edit Layer form; empty for every model of the make.</summary>
    [ObservableProperty] private string _editLayerModel = string.Empty;

    /// <summary>Why the last layer edit was refused; empty when none.</summary>
    [ObservableProperty] private string _layerProblem = string.Empty;

    /// <summary>True while Remove Layer waits for an answer.</summary>
    [ObservableProperty] private bool _isConfirmingRemoveLayer;

    /// <summary>Add Layer: opens the form (make, applies to, model).</summary>
    [RelayCommand]
    private void AddLayer()
    {
        if (_layers is null) return;
        HookLayers();
        IsEditingLayer = false;
        _layers.ReloadChoices();
        IsAddingLayer = true;
    }

    /// <summary>Adds the layer of the form and shows it in the layer bar.</summary>
    [RelayCommand]
    private void ConfirmAddLayer()
    {
        if (_layers is null) return;
        HookLayers();
        if (!_layers.AddLayerCommand.CanExecute(null)) { LayerProblem = _layers.ModelHint.Length > 0 ? _layers.ModelHint : "Pick a make."; return; }
        _layers.AddLayerCommand.Execute(null);
        LayerProblem = string.Empty;
        IsAddingLayer = false;
    }

    private bool HasLayerSelected() => SelectedScopeChoice?.Layer is not null;

    /// <summary>Edit Layer: opens the form on the layer on view.</summary>
    [RelayCommand(CanExecute = nameof(HasLayerSelected))]
    private void EditLayer()
    {
        if (SelectedScopeChoice?.Layer is not { } layer) return;
        IsAddingLayer = false;
        EditLayerMake = layer.Make;
        EditLayerModel = layer.Model ?? string.Empty;
        LayerProblem = string.Empty;
        IsEditingLayer = true;
    }

    /// <summary>Saves the make and model of the layer on view.</summary>
    [RelayCommand]
    private void SaveLayer()
    {
        if (_layers is null || SelectedScopeChoice?.Layer is not { } layer) return;
        HookLayers();
        try
        {
            var problem = _layers.RenameLayer(layer, EditLayerMake, EditLayerModel);
            if (problem is not null) { LayerProblem = problem; return; }
        }
        catch (UnauthorizedAccessException ex) { LayerProblem = ex.Message; return; }
        LayerProblem = string.Empty;
        IsEditingLayer = false;
        var index = ScopeChoices.ToList().FindIndex(c => ReferenceEquals(c.Layer, layer));
        if (index >= 0)
        {
            ScopeChoices[index] = new ScopeChoice(LayerName(layer), layer);
            SelectedScopeChoice = ScopeChoices[index];
        }
    }

    /// <summary>Remove Layer asks first: every change in the layer goes with it.</summary>
    [RelayCommand]
    private void RemoveLayer() => IsConfirmingRemoveLayer = SelectedScopeChoice?.Layer is not null;

    /// <summary>Answers Remove Layer with yes.</summary>
    [RelayCommand]
    private void ConfirmRemoveLayer()
    {
        IsConfirmingRemoveLayer = false;
        if (_layers is null || SelectedScopeChoice?.Layer is not { } layer) return;
        HookLayers();
        IsEditingLayer = false;
        _layers.RemoveLayer(layer);
    }

    /// <summary>Closes the layer forms.</summary>
    [RelayCommand]
    private void CancelLayerForm()
    {
        IsAddingLayer = false; IsEditingLayer = false; IsConfirmingRemoveLayer = false; LayerProblem = string.Empty;
        _layers?.CancelAddLayerCommand.Execute(null);
    }
}
