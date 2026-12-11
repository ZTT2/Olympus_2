using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Override layers in the draft editor: pick or add a layer (make, or make and model), list that scope's resolved suite and
/// edit a resolved test through the same <see cref="TestEditorViewModel"/> with the base values shown. The op for the
/// test is derived with <see cref="OverrideOpBuilder.Derive"/> against the suite below the layer and written into the layer
/// of the <see cref="SuiteDefinition"/> it was given; <c>changed</c> tells the draft it is dirty.
/// </summary>
public sealed partial class ScopeViewModel : ObservableObject, IPageScope, IDisposable
{

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly SuiteDefinition _definition;
    private readonly Action _changed;
    private readonly Func<int>? _editCount;
    private (int Count, OverrideLayer Layer, ResolvedSuite Suite)? _resolvedCache;
    private (int Count, OverrideLayer Layer, System.Collections.Generic.IReadOnlyList<ScopedPage> Pages)? _pagesCache;

    // The selected layer's resolved suite (the make layer below a model layer included), cached by the draft's edit count.
    private ResolvedSuite Resolved(OverrideLayer layer)
    {
        if (_editCount is { } count && _resolvedCache is { } c && c.Count == count() && ReferenceEquals(c.Layer, layer)) return c.Suite;
        var makeLayer = MakeLayerOf(layer);
        var resolved = IsModelLayer(layer)
            ? SuiteResolver.ResolveLayers(_definition, makeLayer, layer)
            : SuiteResolver.ResolveLayers(_definition, layer, null);
        if (_editCount is { } now) _resolvedCache = (now(), layer, resolved);
        return resolved;
    }

    /// <summary>Drops the cached resolved layer and pages, so the next read resolves again (after a write that was refused part-way).</summary>
    internal void ForgetResolved()
    {
        _resolvedCache = null;
        _pagesCache = null;
    }

    private bool TouchesTest(OverrideLayer? layer, string id) => layer != null && layer.Ops.Any(o => !IsPageOp(o) && Same(KeyOf(o), id));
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

    /// <summary>The make picked for a new layer (one of <see cref="Makes"/>).</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddLayerCommand))] private string _newMake = string.Empty;

    /// <summary>The model picked for a new layer; empty or <see cref="MakeModelChoices.AllModels"/> means every model of the make.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddLayerCommand))] private string _newModel = string.Empty;

    /// <summary>What a new layer applies to: <see cref="AppliesToMake"/> (every model of the make) or <see cref="AppliesToModel"/>.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddLayerCommand))] private string _appliesTo = AppliesToMake;

    /// <summary>The Applies to choice for a layer on every model of a make.</summary>
    public const string AppliesToMake = "Make";

    /// <summary>The Applies to choice for a layer on one model.</summary>
    public const string AppliesToModel = "Model";

    /// <summary>The Applies to choices.</summary>
    public System.Collections.Generic.IReadOnlyList<string> AppliesToChoices { get; } = new[] { AppliesToMake, AppliesToModel };

    /// <summary>The makes of the suite's modality (Resources reference models).</summary>
    public ObservableCollection<string> Makes { get; } = new();

    /// <summary>"All models" and the models of <see cref="NewMake"/>; refreshed when the make changes.</summary>
    public ObservableCollection<string> Models { get; } = new();

    /// <summary>True while the Add an override layer form is open beside existing layers (Add layer was pressed).</summary>
    [ObservableProperty] private bool _isAddingLayer;

    /// <summary>The resolved test selected in the list.</summary>
    [ObservableProperty] private ResolvedTest? _selectedTest;

    /// <summary>The form for <see cref="SelectedTest"/> with the base values; null when none.</summary>
    [ObservableProperty] private TestEditorViewModel? _editor;

    /// <summary>Lets go of the open form (its timers stop and its picture bitmaps and reads are released); the owner calls it when the scope is closed or replaced (A22-21).</summary>
    public void Dispose()
    {
        Editor = null;
        GC.SuppressFinalize(this);
    }

    /// <summary>The form being replaced is disposed, so its timers stop and its picture bitmaps and reads are let go.</summary>
    partial void OnEditorChanging(TestEditorViewModel? oldValue, TestEditorViewModel? newValue) => oldValue?.Dispose();

    /// <summary>Shown when an override op could not be applied; empty otherwise.</summary>
    [ObservableProperty] private string _problemText = string.Empty;

    /// <summary>
    /// The selected test beside the same test of the suite below the layer, one row per field with the changed ones marked; it is
    /// updated whenever the selected test or one of its fields changes.
    /// </summary>
    public TestComparisonViewModel Comparison { get; } = new();

    /// <summary>
    /// What Override This Test last did: how editing the selected test writes its op in this layer. Empty until the command runs
    /// or the selection changes.
    /// </summary>
    [ObservableProperty] private string _overrideHint = string.Empty;

    /// <summary>
    /// Creates the scope editor over <paramref name="definition"/>; <paramref name="changed"/> runs after each layer edit.
    /// <paramref name="canEdit"/> is false for a user who may not edit suites: the toolbar is then hidden. <paramref name="editCount"/> reads
    /// the draft's <see cref="SuiteDraftViewModel.EditCount"/>: the selected layer's resolved suite and <see cref="Pages"/> are cached until it
    /// changes (A22-20); null resolves on every read.
    /// </summary>
    public ScopeViewModel(SuiteDefinition definition, Action changed, bool canEdit = true,
        Func<MakeModelChoices>? choices = null, Action<Action>? openReferenceModelEditor = null, string? modality = null, Func<int>? editCount = null)
    {
        _definition = definition;
        _editCount = editCount;
        _changed = changed;
        CanEdit = canEdit;
        _loadChoices = choices ?? (() => new MakeModelChoices(Array.Empty<(string, string)>()));
        _openReferenceModelEditor = openReferenceModelEditor;
        Modality = modality;
        foreach (var l in definition.Overrides) Layers.Add(l);
        Layers.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasLayers)); OnPropertyChanged(nameof(HasNoLayers)); OnPropertyChanged(nameof(LayerCountText));
            OnPropertyChanged(nameof(ShowForm)); OnPropertyChanged(nameof(ShowDetail));
        };
        ReloadChoices();
        SelectedLayer = Layers.FirstOrDefault();
    }

    private readonly Func<MakeModelChoices> _loadChoices;
    private readonly Action<Action>? _openReferenceModelEditor;
    private MakeModelChoices _choices = new(Array.Empty<(string, string)>());

    /// <summary>Reads the reference models again, so a make or model added on the Resources page shows in the dropdowns.</summary>
    public void ReloadChoices()
    {
        _choices = _loadChoices();
        Makes.Clear();
        foreach (var make in _choices.Makes) Makes.Add(make);
        RefreshModels();
    }

    private void RefreshModels()
    {
        Models.Clear();
        foreach (var model in _choices.ModelsOfWithAll(NewMake)) Models.Add(model);
    }

    /// <summary>The modality of the suite (for example "CT"), or null when unknown.</summary>
    public string? Modality { get; }

    /// <summary>The lead line under the screen title.</summary>
    public string LeadText => string.IsNullOrWhiteSpace(Modality)
        ? "Override layers change tests for one make, or one model, of unit. Without a layer every unit gets the same tests."
        : $"Override layers change tests for one make, or one model, of {Modality} unit. Without a layer every {Modality} unit gets the same tests.";

    /// <summary>True when Add To Resources can open the reference model editor.</summary>
    public bool CanAddToResources => _openReferenceModelEditor is not null;

    /// <summary>Opens the Resources reference model editor as a dialog; the choices are read again after it saves.</summary>
    [RelayCommand(CanExecute = nameof(CanAddToResources))]
    private void AddToResources() => _openReferenceModelEditor?.Invoke(ReloadChoices);

    /// <summary>True when the draft has override layers.</summary>
    public bool HasLayers => Layers.Count > 0;

    /// <summary>True when the draft has no override layers (the list shows its empty state).</summary>
    public bool HasNoLayers => Layers.Count == 0;

    /// <summary>"0 layers", "1 layer", "2 layers": the count in the list header.</summary>
    public string LayerCountText => Layers.Count.Plural("layer");

    /// <summary>True when the right side shows the Add an override layer form: Add layer was pressed, or there is no layer to show.</summary>
    public bool ShowForm => IsAddingLayer || !HasLayer;

    /// <summary>True when the right side shows the selected layer's tests and comparison.</summary>
    public bool ShowDetail => !ShowForm;

    partial void OnIsAddingLayerChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowForm)); OnPropertyChanged(nameof(ShowDetail));
    }

    partial void OnNewMakeChanged(string value)
    {
        OnPropertyChanged(nameof(ModelHint));
        RefreshModels();
        NewModel = MakeModelChoices.AllModels;
    }

    partial void OnAppliesToChanged(string value)
    {
        OnPropertyChanged(nameof(ModelEnabled));
        OnPropertyChanged(nameof(ModelHint));
        if (value == AppliesToMake) NewModel = MakeModelChoices.AllModels;
    }

    /// <summary>Says why Add layer is off when Applies To is Model and no model is picked (changing the make resets the model to "All models"); empty otherwise.</summary>
    public string ModelHint => AppliesTo == AppliesToModel && !string.IsNullOrWhiteSpace(NewMake) && !HasConcreteModel() ? "Pick a model, or set Applies To to Make." : string.Empty;

    private bool HasConcreteModel() => !string.IsNullOrWhiteSpace(NewModel) && !Same(NewModel, MakeModelChoices.AllModels);

    partial void OnNewModelChanged(string value) => OnPropertyChanged(nameof(ModelHint));

    /// <summary>True when the Model dropdown can be used (the layer applies to one model).</summary>
    public bool ModelEnabled => AppliesTo == AppliesToModel;

    /// <summary>Add layer in the list header: opens the form beside the existing layers.</summary>
    [RelayCommand]
    private void ShowAddForm() => IsAddingLayer = true;

    /// <summary>Cancel on the form: closes it and clears the picks.</summary>
    [RelayCommand]
    private void CancelAddLayer()
    {
        NewMake = string.Empty;
        NewModel = string.Empty;
        AppliesTo = AppliesToMake;
        IsAddingLayer = false;
    }

    /// <summary>True when the user may edit suites; the toolbar buttons are hidden otherwise.</summary>
    public bool CanEdit { get; }

    /// <summary>True when a layer is selected.</summary>
    public bool HasLayer => SelectedLayer != null;

    /// <summary>True when a test is selected, so the comparison is shown.</summary>
    public bool HasComparison => SelectedTest != null && SelectedLayer != null;

    /// <summary>The display name of a <see cref="ResolvedOrigin"/> value: "Base", "Make layer" or "Model layer".</summary>
    public static string OriginLabel(string? origin) => origin switch
    {
        ResolvedOrigin.Make => "Make layer",
        ResolvedOrigin.Model => "Model layer",
        _ => "Base"
    };

    /// <summary>The origin of every test of the selected scope's resolved suite by test id, for tinting the outline (<see cref="OutlineViewModel.SetOrigins"/>).</summary>
    public System.Collections.Generic.IReadOnlyDictionary<string, string> OriginsById()
    {
        var origins = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in Tests) origins.TryAdd(t.Test.Id, t.Origin);   // a draft with problems may repeat an id
        return origins;
    }

    private void UpdateComparison()
    {
        OnPropertyChanged(nameof(HasComparison));
        if (SelectedTest is not { } selected || SelectedLayer == null) { Comparison.Update(null, null); return; }
        Comparison.Update(_below.Find(selected.Test.Id)?.Test, selected.Test);
    }

    private void NotifyCommands()
    {
        RemoveInLayerCommand.NotifyCanExecuteChanged();
        RevertToBaseCommand.NotifyCanExecuteChanged();
        OverrideThisTestCommand.NotifyCanExecuteChanged();
        AddTestHereCommand.NotifyCanExecuteChanged();
    }

    private static bool Same(string? a, string? b) =>
        string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsModelLayer(OverrideLayer layer) => !string.IsNullOrWhiteSpace(layer.Model);

    private OverrideLayer? MakeLayerOf(OverrideLayer layer) =>
        _definition.Overrides.FirstOrDefault(l => string.IsNullOrWhiteSpace(l.Model) && Same(l.Make, layer.Make));

    partial void OnSelectedLayerChanged(OverrideLayer? value)
    {
        if (value is not null) IsAddingLayer = false;
        OnPropertyChanged(nameof(HasLayer));
        OnPropertyChanged(nameof(ShowForm));
        OnPropertyChanged(nameof(ShowDetail));
        NotifyCommands();
        Refresh(null);
    }

    partial void OnSelectedTestChanged(ResolvedTest? value)
    {
        NotifyCommands();
        UpdateComparison();
        if (!_keepEditor) OverrideHint = string.Empty;
        if (_keepEditor) return;
        if (value == null || SelectedLayer == null) { Editor = null; return; }
        var index = Tests.IndexOf(value);
        _afterId = index > 0 ? Tests[index - 1].Test.Id : null;
        _editedKey = value.Test.Id;
        Editor = new TestEditorViewModel(value.Test, OnTestEdited, _below.Find(value.Test.Id)?.Test, null, SuiteDraftViewModel.TimerFactory?.Invoke());
    }

    /// <summary>Rebuilds the list from the definition, keeping <paramref name="keepId"/> selected when it still exists.</summary>
    private void Refresh(string? keepId)
    {
        Tests.Clear();
        SelectedTest = null;
        Editor = null;
        ProblemText = string.Empty;
        _resolvedCache = null;
        _pagesCache = null;
        if (SelectedLayer is not { } layer)
        {
            _below = SuiteResolver.ResolveLayers(_definition, null, null);
            return;
        }
        var makeLayer = MakeLayerOf(layer);
        _below = IsModelLayer(layer)
            ? SuiteResolver.ResolveLayers(_definition, makeLayer, null)
            : SuiteResolver.ResolveLayers(_definition, null, null);
        var resolved = Resolved(layer);
        foreach (var t in resolved.Tests) Tests.Add(t);
        ProblemText = string.Join(" ", resolved.Problems.Select(p => p.Message));
        if (keepId != null) SelectedTest = Tests.FirstOrDefault(t => Same(t.Test.Id, keepId));
        NotifyCommands();
    }

    private static string? KeyOf(OverrideOp op) => op.Op == OverrideOp.Add ? op.Test?.Id : op.Op == OverrideOp.AddPage ? op.Page?.Id : op.Id;

    private static bool IsPageOp(OverrideOp op) => op.Op is OverrideOp.AddPage or OverrideOp.PatchPage or OverrideOp.RemovePage;

    private void WriteOp(string id, OverrideOp? op, bool page = false)
    {
        if (SelectedLayer is not { } layer) return;
        var at = layer.Ops.FindIndex(o => IsPageOp(o) == page && Same(KeyOf(o), id));
        if (op == null) { if (at >= 0) layer.Ops.RemoveAt(at); }
        else if (at >= 0) layer.Ops[at] = op;
        else layer.Ops.Add(op);
        _changed();
    }

    private static SuiteTest Copy(SuiteTest t) =>
        JsonSerializer.Deserialize<SuiteTest>(JsonSerializer.Serialize(t, Json), Json) ?? new SuiteTest();

    /// <inheritdoc />
    public bool IsLayer => SelectedLayer != null;

    /// <summary>
    /// The pages of the selected layer's resolved suite tagged by origin (base pages first, then pages added in the layer in op
    /// order), then the base pages this layer removed, tagged <see cref="PageOrigin.RemovedInLayer"/>. Empty when no layer is selected.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<ScopedPage> Pages
    {
        get
        {
            if (SelectedLayer is not { } layer) return Array.Empty<ScopedPage>();
            if (_editCount is { } count && _pagesCache is { } c && c.Count == count() && ReferenceEquals(c.Layer, layer)) return c.Pages;
            var makeLayer = MakeLayerOf(layer);
            var model = IsModelLayer(layer);
            var resolved = Resolved(layer);
            bool Touched(OverrideLayer? l, string id) => l != null && l.Ops.Any(o => IsPageOp(o) && Same(KeyOf(o), id));
            var list = new System.Collections.Generic.List<ScopedPage>();
            foreach (var page in resolved.Pages)
            {
                var origin = _below.Pages.All(b => !Same(b.Id, page.Id)) ? PageOrigin.AddedInLayer
                    : Touched(layer, page.Id) ? (model ? PageOrigin.ModelLayer : PageOrigin.MakeLayer)
                    : model && Touched(makeLayer, page.Id) ? PageOrigin.MakeLayer
                    : PageOrigin.Base;
                list.Add(new ScopedPage(page, origin));
            }
            foreach (var gone in _below.Pages.Where(b => resolved.Pages.All(p => !Same(p.Id, b.Id))))
                list.Add(new ScopedPage(gone, PageOrigin.RemovedInLayer));
            if (_editCount is { } now) _pagesCache = (now(), layer, list);
            return list;
        }
    }

    /// <inheritdoc />
    public SuitePage? BasePage(string id) => _below.Pages.FirstOrDefault(p => Same(p.Id, id));

    /// <summary>
    /// Writes the layer's op for page <paramref name="pageId"/>: <see cref="OverrideOpBuilder.DerivePage"/> against the page
    /// below the layer. A null <paramref name="edited"/> removes it (<c>removePage</c> for a base page; for a page added here the
    /// <c>addPage</c> is deleted); an edit equal to the base drops the op, which restores a removed page.
    /// </summary>
    public void Write(string pageId, SuitePage? edited)
    {
        if (SelectedLayer == null) return;
        WriteOp(pageId, OverrideOpBuilder.DerivePage(BasePage(pageId), edited), true);
        OnPropertyChanged(nameof(Pages));
    }

    /// <inheritdoc />
    public System.Collections.Generic.IReadOnlyList<string> TestIds => SelectedLayer != null
        ? Tests.Select(t => t.Test.Id).ToList()
        : _definition.Tests.Select(t => t.Id).ToList();

    private void OnTestEdited()
    {
        if (Editor == null || _editedKey == null) return;
        var baseTest = _below.Find(_editedKey)?.Test;
        WriteOp(_editedKey, OverrideOpBuilder.Derive(baseTest, Copy(Editor.Test), _afterId));
        RefreshOrigin(_editedKey);
        UpdateComparison();
    }

    /// <summary>
    /// Updates the edited row's origin label (base / layer) without rebuilding the form being typed in. The label can only change when the
    /// edit wrote or dropped the layer's op for the test, so the layer is re-resolved only then, not on every keystroke (A22-20).
    /// </summary>
    private void RefreshOrigin(string id)
    {
        if (SelectedLayer is not { } layer || SelectedTest is not { } selected) return;
        var model = IsModelLayer(layer);
        var expected = TouchesTest(layer, id) ? (model ? ResolvedOrigin.Model : ResolvedOrigin.Make)
            : model && TouchesTest(MakeLayerOf(layer), id) ? ResolvedOrigin.Make
            : ResolvedOrigin.Base;
        if (expected == selected.Origin) return;
        var resolved = Resolved(layer);
        var fresh = resolved.Tests.FirstOrDefault(t => Same(t.Test.Id, id));
        var index = Tests.IndexOf(selected);
        if (fresh == null || index < 0 || fresh.Origin == selected.Origin) return;
        _keepEditor = true;
        try { Tests[index] = new ResolvedTest(selected.Test, fresh.Origin); SelectedTest = Tests[index]; }
        finally { _keepEditor = false; }
    }

    // A model layer needs a model: "All models" would otherwise quietly make a make-wide layer (A22-22).
    private bool CanAddLayer() => !string.IsNullOrWhiteSpace(NewMake)
        && (AppliesTo != AppliesToModel || HasConcreteModel());

    /// <summary>Adds a layer for <see cref="NewMake"/> (and <see cref="NewModel"/>) and selects it; an existing one is selected instead.</summary>
    [RelayCommand(CanExecute = nameof(CanAddLayer))]
    private void AddLayer()
    {
        var make = NewMake.Trim();
        var model = string.IsNullOrWhiteSpace(NewModel) || Same(NewModel, MakeModelChoices.AllModels) ? null : NewModel.Trim();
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
        AppliesTo = AppliesToMake;
        IsAddingLayer = false;
        SelectedLayer = layer;
    }

    private bool HasTest() => SelectedTest != null && SelectedLayer != null;

    private bool CanAddHere() => SelectedLayer != null && (SelectedTest != null || Tests.Count == 0);

    private bool IdTaken(string id) =>
        _definition.Find(id) != null
        || Tests.Any(t => Same(t.Test.Id, id))
        || _definition.Overrides.Any(l => l.Ops.Any(o => Same(KeyOf(o), id)));

    /// <summary>
    /// Adds a new numeric test (free id "test" + n, name "New test n") to this scope as an <c>add</c> op placed after the
    /// selected test, in the same section, and selects it. With an empty scope it is added at the end of its section.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddHere))]
    private void AddTestHere()
    {
        if (SelectedLayer == null) return;
        var after = SelectedTest?.Test;
        var test = SuiteIds.NewNumberedTest(IdTaken, after?.Section);
        WriteOp(test.Id, OverrideOpBuilder.Derive(null, test, after?.Id));
        Refresh(test.Id);
    }

    /// <summary>
    /// Starts overriding the selected test in this scope. An unchanged test has no op (<see cref="OverrideOpBuilder.Derive"/>
    /// returns null), so nothing is written yet: the test is kept selected for editing and <see cref="OverrideHint"/> says that
    /// changing a field writes the patch (and changing it back drops it). A test already overridden here, or added here, says so.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasTest))]
    private void OverrideThisTest()
    {
        if (SelectedTest is not { } t || SelectedLayer is not { } layer) return;
        var id = _editedKey ?? t.Test.Id;
        if (Editor == null) Editor = new TestEditorViewModel(t.Test, OnTestEdited, _below.Find(id)?.Test, null, SuiteDraftViewModel.TimerFactory?.Invoke());
        OverrideHint = layer.Ops.Any(o => Same(KeyOf(o), id))
            ? "This test is already changed in this scope. Edit a field to change it further."
            : _below.Find(id) == null
                ? "This test is added in this scope. Edit it directly."
                : "Change a field to override this test in this scope; the patch is written when a field differs from the base.";
    }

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

    /// <summary>
    /// Edit Layer (the Input Pages screen's layer bar): gives a layer another make or model. Refused (with the reason) when another layer
    /// has that make and model, or when a make layer would get a model while model layers of its make lean on it.
    /// </summary>
    public string? RenameLayer(OverrideLayer layer, string make, string? model)
    {
        make = make.Trim();
        model = string.IsNullOrWhiteSpace(model) || Same(model, MakeModelChoices.AllModels) ? null : model.Trim();
        if (make.Length == 0) return "Pick a make.";
        if (_definition.Overrides.Any(l => !ReferenceEquals(l, layer) && Same(l.Make, make) && Same(l.Model, model)))
            return "Another layer is already for " + (model is null ? make + " (all models)" : make + " " + model) + ".";
        layer.Make = make;
        layer.Model = model;
        _changed();
        var index = Layers.IndexOf(layer);
        if (index >= 0) { Layers[index] = layer; }
        Refresh(null);
        return null;
    }

    /// <summary>Removes a layer and every change it holds.</summary>
    public void RemoveLayer(OverrideLayer layer)
    {
        _definition.Overrides.Remove(layer);
        Layers.Remove(layer);
        _changed();
        if (ReferenceEquals(SelectedLayer, layer)) SelectedLayer = null;
        else Refresh(null);
    }

    /// <summary>
    /// The resolved page with this id in <paramref name="layer"/> (the make layer below a model layer included), or null. Used by the
    /// Properties panel's By make and model values; it does not change the selected layer.
    /// </summary>
    public SuitePage? PageIn(OverrideLayer layer, string pageId) => Resolved(layer).Pages.FirstOrDefault(p => Same(p.Id, pageId));

    /// <summary>
    /// Writes a page edit into <paramref name="layer"/> (a page patch against the page below it) without moving the layer selection.
    /// Throws <see cref="InvalidOperationException"/> when the edit changes an identity field.
    /// </summary>
    public void WritePageIn(OverrideLayer layer, string pageId, SuitePage? edited)
    {
        var makeLayer = MakeLayerOf(layer);
        var below = IsModelLayer(layer) ? SuiteResolver.ResolveLayers(_definition, makeLayer, null) : SuiteResolver.ResolveLayers(_definition, null, null);
        var op = OverrideOpBuilder.DerivePage(below.Pages.FirstOrDefault(p => Same(p.Id, pageId)), edited);
        var at = layer.Ops.FindIndex(o => IsPageOp(o) && Same(KeyOf(o), pageId));
        if (op == null) { if (at >= 0) layer.Ops.RemoveAt(at); }
        else if (at >= 0) layer.Ops[at] = op;
        else layer.Ops.Add(op);
        _resolvedCache = null;
        _pagesCache = null;
        _changed();
        if (ReferenceEquals(SelectedLayer, layer)) OnPropertyChanged(nameof(Pages));
    }
}

/// <summary>One field of the side-by-side comparison of a scope's test with the base test.</summary>
/// <param name="Field">The field name, such as "Name" or "Limits max".</param>
/// <param name="BaseText">The field as it reads in the base suite (the suite below the layer); a dash when the test is not there or the field is empty.</param>
/// <param name="ScopeText">The field as it reads in this scope; a dash when empty.</param>
/// <param name="IsChanged">True when this scope's value differs from the base; the row is highlighted.</param>
public sealed record TestComparisonRow(string Field, string BaseText, string ScopeText, bool IsChanged);

/// <summary>One changed walkthrough step of the comparison, in words ("Step 2: image changed"); the pane highlights it like a changed row.</summary>
/// <param name="Text">The wording, such as "Step 3: text changed" or "Step 4: added".</param>
public sealed record TestComparisonStepLine(string Text);

/// <summary>
/// The selected test of an override layer's scope beside the base test, one <see cref="TestComparisonRow"/> per field. The rows are
/// built by <see cref="Compare"/> and replaced by <see cref="Update"/>, so the pane keeps one view model while the test is edited.
/// </summary>
public sealed partial class TestComparisonViewModel : ObservableObject
{
    /// <summary>The text shown instead of an empty field.</summary>
    public const string Dash = "\u2014";

    /// <summary>The notice shown when the test has no base test (it is added in the layer).</summary>
    public const string NotInBase = "Not in the base suite";

    private static readonly JsonSerializerOptions KeyJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>The rows, one per field; empty when no test is selected.</summary>
    [ObservableProperty] private System.Collections.Generic.IReadOnlyList<TestComparisonRow> _rows = Array.Empty<TestComparisonRow>();

    /// <summary><see cref="NotInBase"/> when the test has no base test; empty otherwise.</summary>
    [ObservableProperty] private string _notice = string.Empty;

    /// <summary>A short line such as "2 fields differ from the base."; empty when no test is shown.</summary>
    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>How many rows are changed.</summary>
    [ObservableProperty] private int _changedCount;

    /// <summary>The walkthrough steps that differ from the base, one line each ("Step 2: image changed"); empty when the walkthrough steps are the same or the test has no base test.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStepChanges))]
    private System.Collections.Generic.IReadOnlyList<TestComparisonStepLine> _stepChanges = Array.Empty<TestComparisonStepLine>();

    /// <summary>True when <see cref="StepChanges"/> has lines to show.</summary>
    public bool HasStepChanges => StepChanges.Count > 0;

    /// <summary>Creates an empty comparison.</summary>
    public TestComparisonViewModel() { }

    /// <summary>Creates the comparison of <paramref name="baseTest"/> with <paramref name="scopeTest"/>.</summary>
    public TestComparisonViewModel(SuiteTest? baseTest, SuiteTest? scopeTest) => Update(baseTest, scopeTest);

    /// <summary>Rebuilds <see cref="Rows"/>, <see cref="Notice"/>, <see cref="Summary"/> and <see cref="ChangedCount"/> for a pair of tests.</summary>
    public void Update(SuiteTest? baseTest, SuiteTest? scopeTest)
    {
        var rows = Compare(baseTest, scopeTest);
        Rows = rows;
        ChangedCount = rows.Count(r => r.IsChanged);
        StepChanges = baseTest == null || scopeTest == null ? Array.Empty<TestComparisonStepLine>() : CompareSteps(baseTest, scopeTest);
        Notice = scopeTest != null && baseTest == null ? NotInBase : string.Empty;
        Summary = scopeTest == null ? string.Empty
            : baseTest == null ? string.Empty
            : ChangedCount == 0 ? "No differences from the base."
            : ChangedCount == 1 ? "1 field differs from the base."
            : ChangedCount + " fields differ from the base.";
    }

    /// <summary>
    /// Compares two tests field by field: Name, Section, Kind, Reference, Criteria, Condition, Formula, Result unit, Decimals,
    /// Limits min / max / pass, Inputs and Walkthrough (the last two as summaries, but changed when any value in them differs).
    /// A missing test reads as a dash in every row. Both missing gives no rows.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<TestComparisonRow> Compare(SuiteTest? baseTest, SuiteTest? scopeTest)
    {
        if (baseTest == null && scopeTest == null) return Array.Empty<TestComparisonRow>();
        var rows = new System.Collections.Generic.List<TestComparisonRow>();

        void Add(string field, Func<SuiteTest, string> text, Func<SuiteTest, string>? key = null)
        {
            var b = baseTest == null ? Dash : text(baseTest!);
            var s = scopeTest == null ? Dash : text(scopeTest!);
            var changed = baseTest == null || scopeTest == null
                ? b != s
                : (key ?? text)(baseTest!) != (key ?? text)(scopeTest!);
            rows.Add(new TestComparisonRow(field, b, s, changed));
        }

        Add("Name", t => Show(t.Name));
        Add("Section", t => Show(t.Section));
        Add("Kind", t => Show(t.Kind));
        Add("Reference", t => Show(t.Reference));
        Add("Criteria", t => Show(t.Criteria));
        Add("Condition", t => Show(t.When));
        Add("Formula", t => Show(t.Formula));
        Add("Result unit", t => Show(t.ResultUnit));
        Add("Decimals", t => t.Decimals.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("Limits min", t => Show(t.Limits?.Min));
        Add("Limits max", t => Show(t.Limits?.Max));
        Add("Limits pass", t => Show(t.Limits?.Pass));
        Add("Inputs", InputsSummary, t => JsonSerializer.Serialize(t.Inputs, KeyJson));
        Add("Walkthrough", WalkthroughSummary, t => JsonSerializer.Serialize(t.Walkthrough, KeyJson));
        return rows;
    }

    /// <summary>
    /// Says which walkthrough steps differ, comparing the two tests' steps by position (numbers start at 1): "Step 2: text changed",
    /// "Step 2: image changed", "Step 2: caption changed", "Step 4: added" or "Step 4: removed", in step order. The wording is
    /// <see cref="SuiteDiff.DescribeStepChange"/>'s, with a capital letter. No lines when the steps are the same.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<TestComparisonStepLine> CompareSteps(SuiteTest baseTest, SuiteTest scopeTest) =>
        SuiteDiff.CompareSteps(Steps(baseTest), Steps(scopeTest))
            .Select(SuiteDiffResult.DescribeStepChange)
            .Where(text => !string.IsNullOrEmpty(text))
            .Select(text => new TestComparisonStepLine(char.ToUpperInvariant(text![0]) + text[1..]))
            .ToList();

    /// <summary>A test's walkthrough steps, a missing step read as an empty one.</summary>
    private static System.Collections.Generic.List<Olympus_2.Models.Testing.WalkthroughStep> Steps(SuiteTest test) =>
        (test.Walkthrough?.Steps ?? new()).Select(s => s ?? new Olympus_2.Models.Testing.WalkthroughStep()).ToList();

    private static string Show(string? value) => string.IsNullOrEmpty(value) ? Dash : value;

    private static string InputsSummary(SuiteTest test)
    {
        if (test.Inputs.Count == 0) return "None";
        return string.Join("; ", test.Inputs.Select(i =>
        {
            var text = string.IsNullOrWhiteSpace(i.Label) ? i.Id : i.Id + " (" + i.Label + ")";
            if (!string.IsNullOrWhiteSpace(i.Unit)) text += " [" + i.Unit + "]";
            if (i.ReadingRule != "1") text += " x" + i.ReadingRule;
            if (i.Nominal is { } nominal) text += " target " + nominal.ToString("G", System.Globalization.CultureInfo.InvariantCulture);
            return text;
        }));
    }

    private static string WalkthroughSummary(SuiteTest test)
    {
        var w = test.Walkthrough;
        var counts = $"{w.Steps.Count} steps, {w.Equipment.Count} equipment, {w.Notes.Count} notes, {w.ManufacturerNotes.Count} manufacturer notes";
        return string.IsNullOrWhiteSpace(w.Purpose) ? counts : w.Purpose.Trim() + " (" + counts + ")";
    }
}
