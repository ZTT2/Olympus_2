using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// Override layers in the draft editor: pick or add a layer (make, or make and model), list that scope's resolved suite and
/// edit a resolved test through the same <see cref="TestEditorViewModel"/> with the base values shown. The op for the
/// test is derived with <see cref="OverrideOpBuilder.Derive"/> against the suite below the layer and written into the layer
/// of the <see cref="SuiteDefinition"/> it was given; <c>changed</c> tells the draft it is dirty.
/// </summary>
public sealed partial class ScopeViewModel : ObservableObject
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly SuiteDefinition _definition;
    private readonly Action _changed;
    private ResolvedSuite _below = SuiteResolver.ResolveLayers(new SuiteDefinition(), null, null);
    private string? _editedKey;
    private string? _afterId;
    private bool _keepEditor;

    /// <summary>The override layers of the definition.</summary>
    public ObservableCollection<OverrideLayer> Layers { get; } = new();

    /// <summary>The tests of the selected layer's resolved suite.</summary>
    public ObservableCollection<ResolvedTest> Tests { get; } = new();

    /// <summary>The layer being edited; null when none.</summary>
    [ObservableProperty] private OverrideLayer? _selectedLayer;

    /// <summary>The make typed for a new layer.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddLayerCommand))] private string _newMake = string.Empty;

    /// <summary>The model typed for a new layer; empty means every model of the make.</summary>
    [ObservableProperty] private string _newModel = string.Empty;

    /// <summary>The resolved test selected in the list.</summary>
    [ObservableProperty] private ResolvedTest? _selectedTest;

    /// <summary>The form for <see cref="SelectedTest"/> with the base values; null when none.</summary>
    [ObservableProperty] private TestEditorViewModel? _editor;

    /// <summary>Shown when an override op could not be applied; empty otherwise.</summary>
    [ObservableProperty] private string _problemText = string.Empty;

    /// <summary>Creates the scope editor over <paramref name="definition"/>; <paramref name="changed"/> runs after each layer edit.</summary>
    public ScopeViewModel(SuiteDefinition definition, Action changed)
    {
        _definition = definition;
        _changed = changed;
        foreach (var l in definition.Overrides) Layers.Add(l);
        SelectedLayer = Layers.FirstOrDefault();
    }

    /// <summary>True when a layer is selected.</summary>
    public bool HasLayer => SelectedLayer != null;

    private static bool Same(string? a, string? b) =>
        string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsModelLayer(OverrideLayer layer) => !string.IsNullOrWhiteSpace(layer.Model);

    private OverrideLayer? MakeLayerOf(OverrideLayer layer) =>
        _definition.Overrides.FirstOrDefault(l => string.IsNullOrWhiteSpace(l.Model) && Same(l.Make, layer.Make));

    partial void OnSelectedLayerChanged(OverrideLayer? value)
    {
        OnPropertyChanged(nameof(HasLayer));
        RemoveInLayerCommand.NotifyCanExecuteChanged();
        RevertToBaseCommand.NotifyCanExecuteChanged();
        Refresh(null);
    }

    partial void OnSelectedTestChanged(ResolvedTest? value)
    {
        RemoveInLayerCommand.NotifyCanExecuteChanged();
        RevertToBaseCommand.NotifyCanExecuteChanged();
        if (_keepEditor) return;
        if (value == null || SelectedLayer == null) { Editor = null; return; }
        var index = Tests.IndexOf(value);
        _afterId = index > 0 ? Tests[index - 1].Test.Id : null;
        _editedKey = value.Test.Id;
        Editor = new TestEditorViewModel(value.Test, OnTestEdited, _below.Find(value.Test.Id)?.Test);
    }

    /// <summary>Rebuilds the list from the definition, keeping <paramref name="keepId"/> selected when it still exists.</summary>
    private void Refresh(string? keepId)
    {
        Tests.Clear();
        SelectedTest = null;
        Editor = null;
        ProblemText = string.Empty;
        if (SelectedLayer is not { } layer)
        {
            _below = SuiteResolver.ResolveLayers(_definition, null, null);
            return;
        }
        var makeLayer = MakeLayerOf(layer);
        _below = IsModelLayer(layer)
            ? SuiteResolver.ResolveLayers(_definition, makeLayer, null)
            : SuiteResolver.ResolveLayers(_definition, null, null);
        var resolved = IsModelLayer(layer)
            ? SuiteResolver.ResolveLayers(_definition, makeLayer, layer)
            : SuiteResolver.ResolveLayers(_definition, layer, null);
        foreach (var t in resolved.Tests) Tests.Add(t);
        ProblemText = string.Join(" ", resolved.Problems.Select(p => p.Message));
        if (keepId != null) SelectedTest = Tests.FirstOrDefault(t => Same(t.Test.Id, keepId));
    }

    private static string? KeyOf(OverrideOp op) => op.Op == OverrideOp.Add ? op.Test?.Id : op.Id;

    private void WriteOp(string id, OverrideOp? op)
    {
        if (SelectedLayer is not { } layer) return;
        var at = layer.Ops.FindIndex(o => Same(KeyOf(o), id));
        if (op == null) { if (at >= 0) layer.Ops.RemoveAt(at); }
        else if (at >= 0) layer.Ops[at] = op;
        else layer.Ops.Add(op);
        _changed();
    }

    private static SuiteTest Copy(SuiteTest t) =>
        JsonSerializer.Deserialize<SuiteTest>(JsonSerializer.Serialize(t, Json), Json) ?? new SuiteTest();

    private void OnTestEdited()
    {
        if (Editor == null || _editedKey == null) return;
        var baseTest = _below.Find(_editedKey)?.Test;
        WriteOp(_editedKey, OverrideOpBuilder.Derive(baseTest, Copy(Editor.Test), _afterId));
        RefreshOrigin(_editedKey);
    }

    /// <summary>Re-resolves the layer and updates the edited row's origin label (base / layer) without rebuilding the form being typed in.</summary>
    private void RefreshOrigin(string id)
    {
        if (SelectedLayer is not { } layer || SelectedTest is not { } selected) return;
        var makeLayer = MakeLayerOf(layer);
        var resolved = IsModelLayer(layer)
            ? SuiteResolver.ResolveLayers(_definition, makeLayer, layer)
            : SuiteResolver.ResolveLayers(_definition, layer, null);
        var fresh = resolved.Tests.FirstOrDefault(t => Same(t.Test.Id, id));
        var index = Tests.IndexOf(selected);
        if (fresh == null || index < 0 || fresh.Origin == selected.Origin) return;
        _keepEditor = true;
        try { Tests[index] = new ResolvedTest(selected.Test, fresh.Origin); SelectedTest = Tests[index]; }
        finally { _keepEditor = false; }
    }

    private bool CanAddLayer() => !string.IsNullOrWhiteSpace(NewMake);

    /// <summary>Adds a layer for <see cref="NewMake"/> (and <see cref="NewModel"/>) and selects it; an existing one is selected instead.</summary>
    [RelayCommand(CanExecute = nameof(CanAddLayer))]
    private void AddLayer()
    {
        var make = NewMake.Trim();
        var model = string.IsNullOrWhiteSpace(NewModel) ? null : NewModel.Trim();
        var layer = Layers.FirstOrDefault(l => Same(l.Make, make) && Same(l.Model, model));
        if (layer == null)
        {
            layer = new OverrideLayer { Make = make, Model = model };
            _definition.Overrides.Add(layer);
            Layers.Add(layer);
            _changed();
        }
        NewMake = string.Empty;
        NewModel = string.Empty;
        SelectedLayer = layer;
    }

    private bool HasTest() => SelectedTest != null && SelectedLayer != null;

    /// <summary>Removes the selected test from the suite in this layer only (a <c>remove</c> op).</summary>
    [RelayCommand(CanExecute = nameof(HasTest))]
    private void RemoveInLayer()
    {
        if (SelectedTest is not { } t) return;
        var id = _editedKey ?? t.Test.Id;
        WriteOp(id, OverrideOpBuilder.Derive(_below.Find(id)?.Test, null, null));
        Refresh(null);
    }

    /// <summary>Drops this layer's changes to the selected test, so it shows the base values again.</summary>
    [RelayCommand(CanExecute = nameof(HasTest))]
    private void RevertToBase()
    {
        if (SelectedTest is not { } t) return;
        var id = _editedKey ?? t.Test.Id;
        WriteOp(id, null);
        Refresh(id);
    }
}
