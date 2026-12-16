using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>One entry of the page header's Add menu: "Add Reference Model", "Add X-ray Detector", "Add Document".</summary>
public sealed record ResourceAddChoice(string Label, IRelayCommand Add);

/// <summary>
/// The page header (RES-01, standards S1): the title and lead, the ⋯ menu (Reload, Standard findings…, Fleet Export…) and one
/// primary Add that works in both views: it adds to the selected tab's current category (reference models, its component
/// catalogue or documents), and the chevron beside it offers the tab's other categories.
/// </summary>
public partial class ResourceViewModel
{
    /// <summary>The header's lead line.</summary>
    public const string Lead = "Reference models, parts, documents and regulations for your units.";

    /// <summary>The primary's label: the selected tab's current category ("Add Reference Model").</summary>
    public string AddText => IsRegulations ? "Add Regulation" : SelectedTab?.CreateText ?? "Add";

    /// <summary>The primary's tooltip without the key.</summary>
    public string AddTip => IsRegulations ? AddText : SelectedTab?.CreateTip is { } tip ? tip.Replace(" (Ctrl+N)", string.Empty) : AddText;

    /// <summary>The header's Add, or null (the button hides) for an account that may not change the library (a trainee, D163).</summary>
    public IRelayCommand? HeaderAddCommand => IsRegulations ? (Regulations.CanEdit ? Regulations.AddCommand : null) : SelectedTab?.CanChange == true ? AddCommand : null;

    /// <summary>The tab's categories for the chevron menu beside Add (empty for a trainee).</summary>
    public IReadOnlyList<ResourceAddChoice> AddChoices => IsReferenceLibrary && SelectedTab is { CanChange: true } tab ? tab.AddChoices : [];

    /// <summary>More than one category to add to: the chevron menu shows.</summary>
    public bool HasAddChoices => AddChoices.Count > 1;

    /// <summary>Ctrl+N and the header's primary: adds to the selected tab's current category, in either view.</summary>
    [RelayCommand]
    private void Add() => SelectedTab?.CreateCommand.Execute(null);

    private void RaiseHeaderChanged()
    {
        OnPropertyChanged(nameof(AddText));
        OnPropertyChanged(nameof(AddTip));
        OnPropertyChanged(nameof(HeaderAddCommand));
        OnPropertyChanged(nameof(AddChoices));
        OnPropertyChanged(nameof(HasAddChoices));
    }
}

public partial class ModalityResourcesViewModel
{
    private IReadOnlyList<ResourceAddChoice>? _addChoices;

    /// <summary>Every entry of the tab (models, catalogue entries and documents): the count on its modality tab (RES-10).</summary>
    public int EntryCount => ModelCount + ComponentCount + ResourceCount;

    partial void OnModelCountChanged(int value) => OnPropertyChanged(nameof(EntryCount));
    partial void OnComponentCountChanged(int value) => OnPropertyChanged(nameof(EntryCount));
    partial void OnResourceCountChanged(int value) => OnPropertyChanged(nameof(EntryCount));

    /// <summary>One Add per category of the tab, in the tab's order: each shows that category and opens its editor.</summary>
    public IReadOnlyList<ResourceAddChoice> AddChoices => _addChoices ??= ViewOptions.Select(view => new ResourceAddChoice(
        view == ResourceViewModel.ModelsView ? "Add Reference Model" : view == ResourceViewModel.ResourcesView ? "Add Document" : $"Add {ComponentTitle}",
        new RelayCommand(() =>
        {
            SelectedView = view;
            CreateCommand.Execute(null);
        }))).ToList();
}
