using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>A record a link field can point at: its sync Uid (what is stored) and the name shown.</summary>
public sealed record LinkOption(string Uid, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One choice of a list field that has fixed choices (shown as a toggle chip).</summary>
public partial class ListChoiceChip : ObservableObject
{
    private readonly Action _changed;

    public ListChoiceChip(string text, bool isOn, Action changed)
    {
        Text = text;
        _isOn = isOn;
        _changed = changed;
    }

    public string Text { get; }

    [ObservableProperty] private bool _isOn;

    partial void OnIsOnChanged(bool value) => _changed();
}

/// <summary>One item of a free list or a picked link (shown as a chip with a remove button).</summary>
public sealed record ListItemChip(string Value, string Text, bool IsUnresolved)
{
    /// <summary>Tooltip for a link value that no longer matches a record (kept as it was, e.g. typed before links existed).</summary>
    public string? Tip => IsUnresolved ? "Not found in the list: kept as it was entered." : null;
}

/// <summary>One editable reference-model field in the editor.</summary>
public partial class ReferenceFieldEditor : ObservableObject
{
    /// <summary>Shown first in drop-downs; choosing it clears the value.</summary>
    public const string NotSpecified = "—";

    private readonly IReadOnlyList<LinkOption> _linkOptions;

    public ReferenceFieldEditor(ReferenceField field, string? value, IReadOnlyList<LinkOption>? linkOptions = null)
    {
        Field = field;
        _value = value;
        _linkOptions = linkOptions ?? Array.Empty<LinkOption>();
        Options = new[] { NotSpecified }.Concat(field.Options).ToArray();
        _selectedOption = string.IsNullOrWhiteSpace(value) ? NotSpecified : value;

        var items = ReferenceModelSchema.SplitList(value, field.NumericItems);
        if (IsChoiceList)
            ChoiceChips = field.Choices!.Select(c => new ListChoiceChip(c, items.Contains(c), () => OnPropertyChanged(nameof(EffectiveValue)))).ToList();
        else if (IsFreeList || IsLinkMany)
            foreach (var item in items) Items.Add(ChipFor(item));
        if (IsLinkOne) _selectedLink = _linkOptions.FirstOrDefault(o => o.Uid == value?.Trim());
    }

    public ReferenceField Field { get; }
    public string Label => Field.DisplayLabel;
    public string Placeholder => Field.Hint ?? (Field.Kind == ReferenceFieldKind.Number ? "Number" : "");

    /// <summary>The field's help: why a physicist needs it, and its tier.</summary>
    public string Help => string.IsNullOrWhiteSpace(Field.Why) ? $"{Field.Tier} field." : $"{Field.Why} ({Field.Tier} field.)";

    public bool IsChoice => Field.Kind is ReferenceFieldKind.Choice or ReferenceFieldKind.YesNo;
    public bool IsTextEntry => Field.Kind is ReferenceFieldKind.Text or ReferenceFieldKind.Number;
    public bool IsChoiceList => Field.Kind == ReferenceFieldKind.List && Field.Choices is { Count: > 0 };
    public bool IsFreeList => Field.Kind == ReferenceFieldKind.List && !IsChoiceList;
    public bool IsLinkMany => Field.Kind == ReferenceFieldKind.Link && Field.LinkMany;
    public bool IsLinkOne => Field.Kind == ReferenceFieldKind.Link && !Field.LinkMany;

    /// <summary>Free lists and multi-links show their chips and an entry row.</summary>
    public bool HasChips => IsFreeList || IsLinkMany;

    public IReadOnlyList<string> Options { get; }
    public IReadOnlyList<ListChoiceChip> ChoiceChips { get; } = Array.Empty<ListChoiceChip>();
    public ObservableCollection<ListItemChip> Items { get; } = new();

    /// <summary>Records a link can still pick (not yet picked).</summary>
    public IReadOnlyList<LinkOption> LinkOptions => _linkOptions.Where(o => Items.All(i => i.Value != o.Uid)).ToList();

    public IReadOnlyList<LinkOption> AllLinkOptions => _linkOptions;
    public bool HasNoLinkOptions => Field.Kind == ReferenceFieldKind.Link && _linkOptions.Count == 0;

    public string NoLinkOptionsText => Field.LinkTarget switch
    {
        ReferenceLinkTarget.Hybrid => "No CT or MR reference models yet.",
        _ => "Nothing in this catalogue yet: add entries on the Resources page."
    };

    [ObservableProperty] private string? _value;
    [ObservableProperty] private string _selectedOption;
    [ObservableProperty] private string? _newItem;
    [ObservableProperty] private LinkOption? _selectedLink;
    [ObservableProperty] private LinkOption? _linkToAdd;

    partial void OnValueChanged(string? value) => OnPropertyChanged(nameof(EffectiveValue));
    partial void OnSelectedOptionChanged(string value) => OnPropertyChanged(nameof(EffectiveValue));
    partial void OnSelectedLinkChanged(LinkOption? value) => OnPropertyChanged(nameof(EffectiveValue));

    partial void OnLinkToAddChanged(LinkOption? value)
    {
        if (value is null) return;
        Items.Add(new ListItemChip(value.Uid, value.Name, false));
        LinkToAdd = null;
        ItemsChanged();
    }

    /// <summary>Adds the typed item (Enter, or the Add button); several items can be typed separated by ";".</summary>
    [RelayCommand]
    private void AddItem()
    {
        foreach (var item in ReferenceModelSchema.SplitList(NewItem, Field.NumericItems))
            if (Items.All(i => i.Value != item)) Items.Add(ChipFor(item));
        NewItem = null;
        ItemsChanged();
    }

    [RelayCommand]
    private void RemoveItem(ListItemChip? chip)
    {
        if (chip is null) return;
        Items.Remove(chip);
        ItemsChanged();
    }

    private void ItemsChanged()
    {
        OnPropertyChanged(nameof(LinkOptions));
        OnPropertyChanged(nameof(EffectiveValue));
    }

    private ListItemChip ChipFor(string item)
    {
        if (Field.Kind != ReferenceFieldKind.Link) return new ListItemChip(item, item, false);
        var option = _linkOptions.FirstOrDefault(o => o.Uid == item);
        return option is null ? new ListItemChip(item, item, true) : new ListItemChip(item, option.Name, false);
    }

    /// <summary>The value to store (null when empty or "not specified").</summary>
    public string? EffectiveValue
    {
        get
        {
            if (IsChoiceList) return ReferenceModelSchema.JoinList(ChoiceChips.Where(c => c.IsOn).Select(c => c.Text));
            if (HasChips) return ReferenceModelSchema.JoinList(Items.Select(i => i.Value));
            if (IsLinkOne) return SelectedLink?.Uid ?? (string.IsNullOrWhiteSpace(Value) ? null : Value.Trim());
            var v = IsChoice ? SelectedOption : Value;
            return string.IsNullOrWhiteSpace(v) || v == NotSpecified ? null : v.Trim();
        }
    }
}

public sealed record ReferenceFieldSection(string Name, IReadOnlyList<ReferenceFieldEditor> Fields)
{
    public string Header => Name.ToUpperInvariant();
}
