using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One choice in the suite outline's inline "Viewing as" scope switcher (CHG-013).</summary>
public sealed record ViewingScopeOption(string Label, OverrideLayer? Layer)
{
    /// <summary>True for the base suite option (no override layer active).</summary>
    public bool IsBase => Layer is null;

    public override string ToString() => Label;
}

/// <summary>
/// Inline manufacturer override switcher and diff preview on the Tests and Outline screen (CHG-013).
/// Reuses <see cref="Scope"/> and its <see cref="ScopeViewModel.Comparison"/> directly so resolution stays in one place.
/// </summary>
public partial class TestSuitesViewModel
{
    private static readonly ViewingScopeOption BaseViewingScope = new("Base", null);
    private ScopeViewModel? _hookedScopeForSwitch;

    /// <summary>Choices shown in the outline's "Viewing as" dropdown: Base followed by each override layer.</summary>
    public ObservableCollection<ViewingScopeOption> ViewingScopes { get; } = new() { BaseViewingScope };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewingOverrideLayer), nameof(IsInlineBaseEditorShown))]
    private ViewingScopeOption? _selectedViewingScope = BaseViewingScope;

    /// <summary>True when an override layer is selected inline in the draft outline (shows resolved tests + Base vs. Override diff).</summary>
    public bool IsViewingOverrideLayer => SelectedViewingScope is { IsBase: false } && Scope is not null;

    /// <summary>True when the base test editor view should show (Editor view active and Viewing as is Base).</summary>
    public bool IsInlineBaseEditorShown => IsEditorView && !IsViewingOverrideLayer;

    /// <summary>True when the open draft has at least one manufacturer override layer.</summary>
    public bool HasOverrideLayers => Scope is { Layers.Count: > 0 };

    private void HookScopeSwitch(ScopeViewModel? value)
    {
        if (_hookedScopeForSwitch is not null)
            _hookedScopeForSwitch.Layers.CollectionChanged -= OnScopeLayersChanged;
        _hookedScopeForSwitch = value;
        if (_hookedScopeForSwitch is not null)
            _hookedScopeForSwitch.Layers.CollectionChanged += OnScopeLayersChanged;
        RefreshViewingScopes();
    }

    private void OnScopeLayersChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshViewingScopes();

    partial void OnSelectedViewingScopeChanged(ViewingScopeOption? value)
    {
        if (value is { Layer: { } layer } && Scope is { } scope)
            scope.SelectedLayer = layer;
        OnPropertyChanged(nameof(IsViewingOverrideLayer));
        OnPropertyChanged(nameof(IsInlineBaseEditorShown));
    }

    private void RefreshViewingScopes()
    {
        var previousLayer = SelectedViewingScope?.Layer;
        ViewingScopes.Clear();
        ViewingScopes.Add(BaseViewingScope);
        if (Scope is { } scope)
        {
            foreach (var layer in scope.Layers)
            {
                var label = string.IsNullOrWhiteSpace(layer.Model) ? layer.Make : $"{layer.Make} · {layer.Model}";
                ViewingScopes.Add(new ViewingScopeOption(label, layer));
            }
        }
        SelectedViewingScope = previousLayer is null
            ? BaseViewingScope
            : ViewingScopes.FirstOrDefault(o => ReferenceEquals(o.Layer, previousLayer)) ?? BaseViewingScope;
        OnPropertyChanged(nameof(HasOverrideLayers));
        OnPropertyChanged(nameof(IsViewingOverrideLayer));
        OnPropertyChanged(nameof(IsInlineBaseEditorShown));
    }

    /// <summary>Opens the Scope screen to add, edit or remove override layers.</summary>
    [RelayCommand]
    private void OpenManageLayers()
    {
        if (HasDraft) ApplyScreen(SuiteScreen.Scope);
    }
}
