using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

// The component catalogue view of a Resources tab (X-ray detectors, transducers, collimators).
public partial class ModalityResourcesViewModel
{
    /// <summary>The catalogue this tab has (X-ray detectors, transducers or collimators), or null when its group has none.</summary>
    public ReferenceComponentKind? ComponentKind { get; private init; }

    /// <summary>The view option that shows the catalogue, e.g. "Transducers" (empty when the tab has no catalogue).</summary>
    public string ComponentsViewLabel => ComponentKind switch
    {
        ReferenceComponentKind.XrayDetector => "X-ray Detectors",
        ReferenceComponentKind.Transducer => "Transducers",
        ReferenceComponentKind.Collimator => "Collimators",
        _ => string.Empty
    };

    /// <summary>Singular, Title Case, for buttons: "X-ray Detector".</summary>
    private string ComponentTitle => ComponentKind switch
    {
        ReferenceComponentKind.XrayDetector => "X-ray Detector",
        ReferenceComponentKind.Transducer => "Transducer",
        ReferenceComponentKind.Collimator => "Collimator",
        _ => "Component"
    };

    private string ComponentLower => ComponentKind is { } k ? ReferenceComponents.Label(k).ToLowerInvariant() : "component";
    private string ComponentPlural => ComponentKind is { } k ? ReferenceComponents.Label(k) + "s" : "Components";

    public bool IsComponentsView => ComponentKind is not null && SelectedView == ComponentsViewLabel;

    public BulkObservableCollection<ReferenceComponent> Components { get; } = new();
    public FlatTreeDataGridSource<ReferenceComponent> ComponentSource { get; private set; } = null!;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyList), nameof(EmptyListText), nameof(ShowNoSelection), nameof(NoSelectionText), nameof(NoMatches), nameof(Summary))]
    private int _componentCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedComponent), nameof(CanEdit), nameof(ShowNoSelection), nameof(DetailTitle))]
    private ReferenceComponent? _selectedComponent;

    [ObservableProperty] private IReadOnlyList<DetailSection> _componentSections = Array.Empty<DetailSection>();

    public bool HasSelectedComponent => SelectedComponent is not null;
    public string ComponentHeader => $"{Name.ToUpperInvariant()} {ComponentLower.ToUpperInvariant()}";

    private FlatTreeDataGridSource<ReferenceComponent> BuildComponentSource() =>
        new FlatTreeDataGridSource<ReferenceComponent>(Components)
            .WithReadOnlyText("Make", c => c.Make)
            .WithReadOnlyText("Model", c => c.Model)
            .WithReadOnlyText("Filled", c => c.Completeness);

    private static bool ComponentMatches(ReferenceComponent c, string text) =>
        text.Length == 0 || c.Make.ContainsText(text) || c.Model.ContainsText(text) || c.Values.Values.Any(v => v.ContainsText(text));

    private void UpdateSelectedComponent()
    {
        SelectedComponent = ComponentSource.RowSelection?.SelectedItem;
        ComponentSections = SelectedComponent is null ? Array.Empty<DetailSection>() : BuildComponentSections(SelectedComponent);
    }

    /// <summary>Details of a catalogue entry grouped by field section; stored keys no longer in the field list go under "Other".</summary>
    public static IReadOnlyList<DetailSection> BuildComponentSections(ReferenceComponent component)
    {
        var fields = component.Fields;
        var sections = new List<DetailSection>
        {
            new("Component", new[]
            {
                Row("Make", component.Make), Row("Model", component.Model), Row("Type", component.KindLabel),
                Row("Last modified", component.ModifiedDisplay == "—" ? null : component.ModifiedDisplay)
            })
        };

        foreach (var group in fields.GroupBy(f => f.Section))
            sections.Add(new DetailSection(group.Key, group.Select(f => Row(f.DisplayLabel, DisplayValue(f, component[f.Key]))).ToList()));

        var known = fields.Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var other = component.Values.Where(kv => !known.Contains(kv.Key)).Select(kv => Row(kv.Key, kv.Value)).ToList();
        if (other.Count > 0) sections.Add(new DetailSection("Other", other));
        return sections;
    }

    private void OpenComponentEditor(ReferenceComponent? existing)
    {
        if (ComponentKind is not { } kind) return;
        var editor = new ReferenceComponentEditorViewModel(_page.Dialog, kind, existing);
        _page.Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (editor.Result is not { } saved) return;
                ReplaceOrAdd(Components, existing, saved);
                ComponentCount = Components.Count;
                Select(ComponentSource, saved);
                UpdateSelectedComponent();
                NotifyUser("Resources", existing is null ? "Catalogue entry created" : "Catalogue entry saved");
            })
            .Show();
    }

    private void DeleteComponent(ReferenceComponent component) =>
        Confirm($"Delete {component.DisplayName}?",
            $"The {ComponentLower} will be permanently removed from the catalogue. It cannot be deleted while it is fitted to a unit.",
            "Catalogue entry deleted", "Could not delete the catalogue entry.",
            () =>
            {
                ReferenceComponents.DeleteComponent(component.Id);
                Components.Remove(component);
                ComponentCount = Components.Count;
            });
}
