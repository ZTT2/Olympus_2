using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The selected unit's Components tab (Equipment Manager): the components fitted to the unit (X-ray detectors,
/// transducers or collimators) with Add, Edit and Remove. The page tells it which unit is selected and it reads the
/// fitted components only while the tab is shown.
/// </summary>
public sealed partial class UnitComponentsViewModel : ViewModelBase
{
    private const string What = "the components";

    private readonly DialogManager _dialog;
    private readonly Action<string, string, bool> _notify;
    private Units? _unit;

    /// <summary>The unit the components were last loaded for.</summary>
    private int? _loadedUnitId;

    private List<ReferenceComponent> _catalogue = new();

    public UnitComponentsViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
    {
        _dialog = dialog;
        _notify = notify;
        IsReadOnly = readOnly;
        ComponentSource = new FlatTreeDataGridSource<UnitComponent>(Components)
            .WithReadOnlyText("Type", c => c.KindLabel)
            .WithReadOnlyText("Make and model", c => c.Name)
            .WithReadOnlyText("Serial number", c => c.SerialNumber ?? "")
            .WithReadOnlyText("Label", c => c.Label ?? "")
            .WithReadOnlyText("Notes", c => c.Notes ?? "");
        ComponentSource.RowSelection!.SelectionChanged += (_, _) => SelectedComponent = ComponentSource.RowSelection?.SelectedItem;
    }

    /// <summary>The tab has no toasts of its own: they go to the page that hosts it.</summary>
    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;

    /// <summary>True once the components of the selected unit have been read since it was selected.</summary>
    public bool IsLoaded { get; private set; }

    public BulkObservableCollection<UnitComponent> Components { get; } = new();
    public FlatTreeDataGridSource<UnitComponent> ComponentSource { get; }

    /// <summary>The catalogue the selected unit's components come from; null when its group has none.</summary>
    public ReferenceComponentKind? Kind { get; private set; }

    /// <summary>The unit's group has a component catalogue (and it is not a PET scanner): the tab is shown.</summary>
    [ObservableProperty] private bool _isAvailable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedComponent), nameof(CanChangeComponent))]
    private UnitComponent? _selectedComponent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNone), nameof(CanAddComponent), nameof(EmptyHint))]
    private int _componentCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNone), nameof(CanAddComponent), nameof(EmptyHint))]
    private bool _hasCatalogue;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNone))] private bool _unitSelected;

    public bool HasSelectedComponent => SelectedComponent is not null;
    public bool CanChangeComponent => HasSelectedComponent && CanEdit;
    public bool CanAddComponent => CanEdit && HasCatalogue;
    public bool ShowNone => UnitSelected && IsAvailable && ComponentCount == 0;

    /// <summary>The fitted components in words, e.g. "X-ray detectors".</summary>
    public string KindPlural => Kind switch
    {
        ReferenceComponentKind.XrayDetector => "X-ray detectors",
        ReferenceComponentKind.Transducer => "transducers",
        ReferenceComponentKind.Collimator => "collimators",
        _ => "components"
    };

    public string KindSingular => Kind is { } kind ? ReferenceComponents.Label(kind) : "Component";
    public string AddText => $"Add {KindSingular}";
    public string ToolbarHint => $"The {KindPlural} fitted to this unit, each with its own serial number.";
    public string EmptyText => $"No {KindPlural} fitted.";

    public string EmptyHint => HasCatalogue
        ? "Add one to record what is fitted to this unit."
        : $"Add {KindPlural} to the catalogue on the Resources page first.";

    /// <summary>Shows <paramref name="unit"/> (null for none) without reading its components yet. Another unit's components never stay on screen.</summary>
    public void SetUnit(Units? unit)
    {
        _unit = unit;
        UnitSelected = unit is not null;
        IsLoaded = false;
        Kind = KindFor(unit);
        IsAvailable = Kind is not null;
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(KindPlural));
        OnPropertyChanged(nameof(KindSingular));
        OnPropertyChanged(nameof(AddText));
        OnPropertyChanged(nameof(ToolbarHint));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(EmptyHint));
        var unitId = unit?.id;
        if (_loadedUnitId != unitId)
        {
            _loadedUnitId = unitId;
            Components.Clear();
            ComponentCount = 0;
            SelectedComponent = null;
            Loading.Forget(What);
        }

        if (unitId is null) Loading.Forget(What);
    }

    private static ReferenceComponentKind? KindFor(Units? unit)
    {
        if (unit is null || string.Equals(unit.Modality, Modalities.NMPET, StringComparison.OrdinalIgnoreCase)) return null;
        return ReferenceComponents.KindForGroup(ModalityGroup.ForModality(unit.Modality)?.Name);
    }

    /// <summary>Shows <paramref name="unit"/> and reads its components now.</summary>
    public void Load(Units? unit)
    {
        SetUnit(unit);
        Read();
    }

    /// <summary>Reads the selected unit's components unless they have been read since it was selected.</summary>
    public void EnsureLoaded()
    {
        if (!IsLoaded) Read();
    }

    private void Read()
    {
        if (_loadedUnitId is not { } id || Kind is not { } kind) return;
        _ = Loading.Run(What, () => (Fitted: ReferenceComponents.GetFitted(id), Catalogue: ReferenceComponents.GetComponents(kind)), data =>
        {
            _catalogue = data.Catalogue;
            HasCatalogue = _catalogue.Count > 0;
            Components.ReplaceAll(data.Fitted);
            ComponentCount = Components.Count;
            SelectedComponent = null;
            IsLoaded = true;
        });
    }

    [RelayCommand]
    private void AddComponent()
    {
        if (IsReadOnly || Kind is not { } kind || _unit is not { id: not null } unit) return;
        ShowEditor(new UnitComponentEditorViewModel(_dialog, unit, kind, _catalogue, null), unit, $"{KindSingular} added");
    }

    [RelayCommand]
    private void EditComponent()
    {
        if (IsReadOnly || Kind is not { } kind || SelectedComponent is not { } component || _unit is not { id: not null } unit) return;
        ShowEditor(new UnitComponentEditorViewModel(_dialog, unit, kind, _catalogue, component), unit, $"{KindSingular} saved");
    }

    private void ShowEditor(UnitComponentEditorViewModel editor, Units unit, string done)
    {
        _dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                Load(unit);
                NotifyUser("Components", done);
            })
            .Show();
    }

    [RelayCommand]
    private void RemoveComponent()
    {
        if (IsReadOnly || SelectedComponent is not { } component || _unit is not { } unit) return;
        var serial = string.IsNullOrWhiteSpace(component.SerialNumber) ? "" : $" (serial {component.SerialNumber})";
        _dialog.CreateDialog($"Remove the {component.Name}{serial} from this unit?", "It stays in the catalogue on the Resources page.")
            .WithPrimaryButton("Remove", () =>
                {
                    Try("Components", () => ReferenceComponents.RemoveFitted(component.Id), "Component removed", "Could not remove the component.");
                    _dialog.Close(true);
                    Load(unit);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }
}
