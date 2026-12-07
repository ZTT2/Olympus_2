using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A unit at the site that can be ticked as used for the exam.</summary>
public partial class DoseUnitChoice : ObservableObject
{
    public DoseUnitChoice(Units unit, bool selected)
    {
        Unit = unit;
        _isSelected = selected;
        Group = ModalityGroup.ForModality(unit.Modality)?.Name ?? (string.IsNullOrWhiteSpace(unit.Modality) ? "Other" : unit.Modality!);
    }

    public Units Unit { get; }

    /// <summary>The unit's make and model (its label without the modality, which the group heading shows).</summary>
    public string Name => ExportService.UnitLabel(Unit);

    public string Label => $"{Name} · {Unit.Modality}";

    public string Detail => string.Join(" · ", new[]
        {
            Unit.Modality,
            Unit.SerialNumber is { Length: > 0 } sn ? $"S/N {sn}" : null,
            Unit.Room is { Length: > 0 } r ? $"Room {r}" : null
        }
        .Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>The modality group the dropdown files the unit under.</summary>
    public string Group { get; }

    /// <summary>The short name a chip shows: the model and, when known, the room.</summary>
    public string ChipText => Unit.Room is { Length: > 0 } r ? $"{Name} · {r}" : Name;

    [ObservableProperty] private bool _isSelected;

    /// <summary>False while the dropdown's search hides it.</summary>
    [ObservableProperty] private bool _isShown = true;

    public bool Matches(string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        var haystack = string.Join(" ", Name, Unit.Modality, Group, Unit.SerialNumber, Unit.Room, Unit.LocalID, Unit.Department);
        return search.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => haystack.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>One modality group in the units dropdown, with its units.</summary>
public partial class DoseUnitGroup : ObservableObject
{
    public DoseUnitGroup(string name, IReadOnlyList<DoseUnitChoice> units)
    {
        Name = name;
        Units = units;
    }

    public string Name { get; }
    public IReadOnlyList<DoseUnitChoice> Units { get; }

    /// <summary>The heading: the group name and how many of its units are ticked.</summary>
    public string Heading => Units.Count(u => u.IsSelected) is var n and > 0 ? $"{Name} ({n} of {Units.Count})" : $"{Name} ({Units.Count})";

    /// <summary>False when the search hides every unit in the group.</summary>
    [ObservableProperty] private bool _isShown = true;

    internal void Refresh(string? search)
    {
        foreach (var u in Units) u.IsShown = u.Matches(search);
        IsShown = Units.Any(u => u.IsShown);
        OnPropertyChanged(nameof(Heading));
    }
}

/// <summary>
/// The "Units used" dropdown of the dose report editor: the site's units grouped by modality group, a search box over make,
/// model, modality, serial number and room, and the ticked units shown as chips under the dropdown (each with a remove button).
/// Several units can be ticked: an exam can use more than one (a CT and its injector room, say).
/// </summary>
public partial class DoseUnitPicker : ObservableObject
{
    public DoseUnitPicker(IEnumerable<DoseUnitChoice> choices)
    {
        foreach (var c in choices.OrderBy(c => c.Group, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Unit.Room).ThenBy(c => c.Name))
        {
            Choices.Add(c);
            c.PropertyChanged += OnChoiceChanged;
        }

        foreach (var g in Choices.GroupBy(c => c.Group))
            Groups.Add(new DoseUnitGroup(g.Key, g.ToList()));
        RefreshSelected();
    }

    public ObservableCollection<DoseUnitChoice> Choices { get; } = new();
    public ObservableCollection<DoseUnitGroup> Groups { get; } = new();

    /// <summary>The ticked units, in the dropdown's order (the chips).</summary>
    public ObservableCollection<DoseUnitChoice> Selected { get; } = new();

    public bool HasNone => Choices.Count == 0;
    public bool HasSelected => Selected.Count > 0;

    /// <summary>Search is offered once the list is long enough to need it.</summary>
    public bool ShowSearch => Choices.Count > 6;

    /// <summary>What the closed dropdown says; null when nothing is ticked (it then shows <see cref="EmptyText"/>).</summary>
    public string? Summary => Selected.Count switch
    {
        0 => null,
        1 => Selected[0].Label,
        var n => $"{n} units"
    };

    /// <summary>The closed dropdown's placeholder.</summary>
    public string EmptyText => HasNone ? "This site has no units recorded" : "Choose the units used";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoMatches))]
    private string? _search;

    public bool HasNoMatches => !HasNone && Groups.All(g => !g.IsShown);

    partial void OnSearchChanged(string? value)
    {
        foreach (var g in Groups) g.Refresh(value);
        OnPropertyChanged(nameof(HasNoMatches));
    }

    [RelayCommand]
    private void Remove(DoseUnitChoice? choice)
    {
        if (choice is not null) choice.IsSelected = false;
    }

    [RelayCommand]
    private void ClearAll()
    {
        foreach (var c in Choices) c.IsSelected = false;
    }

    public IReadOnlyList<int> SelectedIds => Selected.Where(u => u.Unit.id is not null).Select(u => u.Unit.id!.Value).ToList();

    private void OnChoiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DoseUnitChoice.IsSelected)) return;
        RefreshSelected();
        foreach (var g in Groups) g.Refresh(Search);
    }

    private void RefreshSelected()
    {
        Selected.Clear();
        foreach (var c in Choices.Where(c => c.IsSelected)) Selected.Add(c);
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(HasSelected));
    }
}
