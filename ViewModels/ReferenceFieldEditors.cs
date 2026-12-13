using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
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

/// <summary>
/// One item of a free list or a picked link (shown as a chip with a remove button). <see cref="IsCheck"/>: a stored
/// number list "7,5" that may be one number or two; it is kept and saved exactly as stored (WP-07).
/// </summary>
public sealed record ListItemChip(string Value, string Text, bool IsUnresolved, bool IsCheck = false)
{
    /// <summary>Tooltip for a link value that no longer matches a record (kept as it was, e.g. typed before links existed).</summary>
    public string? Tip => IsUnresolved ? "Not found in the list: kept as it was entered."
        : IsCheck ? $"Stored as \"{Value}\", which reads as two numbers. It is saved unchanged; if it is one number, remove it and type it again."
        : null;

    /// <summary>The mark on a chip to check.</summary>
    public string? CheckText => !IsCheck ? null
        : NumberText.IsAmbiguousList(Text) ? $"check: {Text} may be one number" : $"check: {Text} may hold a decimal comma";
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

        // A stored number is shown with this computer's decimal mark and saved as stored unless it is edited.
        if (field.Kind == ReferenceFieldKind.Number && value is not null)
            _value = _shownNumber = NumberText.ForDisplay(value, CultureInfo.CurrentCulture);
        _storedNumber = value;

        var items = ReferenceModelSchema.SplitList(value, field.NumericItems);
        if (IsChoiceList)
            ChoiceChips = field.Choices!.Select(c => new ListChoiceChip(c, items.Contains(c), () => OnPropertyChanged(nameof(EffectiveValue)))).ToList();
        else if (IsFreeList && field.NumericItems && NumberText.IsAmbiguousStoredList(value))
            Items.Add(new ListItemChip(value!.Trim(), value.Trim(), false, IsCheck: true));
        else if (IsFreeList || IsLinkMany)
            foreach (var item in items) Items.Add(ChipFor(item));
        if (IsLinkOne) _selectedLink = _linkOptions.FirstOrDefault(o => o.Uid == value?.Trim());
    }

    private readonly string? _storedNumber;
    private readonly string? _shownNumber;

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

    /// <summary>A multi-link with records still to pick: only then its Add… list shows (an empty one opened as a blank bar).</summary>
    public bool CanAddLink => IsLinkMany && LinkOptions.Count > 0;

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

    partial void OnValueChanged(string? value)
    {
        OnPropertyChanged(nameof(EffectiveValue));
        OnPropertyChanged(nameof(NumberCheck));
        OnPropertyChanged(nameof(HasNumberCheck));
    }

    /// <summary>
    /// A mark under a Number field (WP-07): stored text with a "," that formulas do not read ("7,5"), until it is typed
    /// again; or typed text that could be read two ways ("1.500", "1,000"), with the value it is read as.
    /// </summary>
    public string? NumberCheck
    {
        get
        {
            if (Field.Kind != ReferenceFieldKind.Number || string.IsNullOrWhiteSpace(Value)) return null;
            if (Value == _shownNumber)
                return NumberText.NeedsCheck(_storedNumber)
                    ? $"check: stored as {_storedNumber!.Trim()}, which formulas do not read; type it again to store it with a point"
                    : null;
            var culture = CultureInfo.CurrentCulture;
            // Only when the mark is not this computer's decimal mark: "1.500" in German is kept as typed and reads 1.5.
            var mark = Value.Contains(',') ? "," : ".";
            if (!NumberText.ParseTyped(Value, culture).Ambiguous || culture.NumberFormat.NumberDecimalSeparator == mark) return null;
            return NumberText.TryParseToday(EffectiveValue, out var read) ? $"check: {Value.Trim()} is read as {read.ToString(culture)}" : null;
        }
    }

    public bool HasNumberCheck => NumberCheck is not null;
    partial void OnSelectedOptionChanged(string value) => OnPropertyChanged(nameof(EffectiveValue));
    partial void OnSelectedLinkChanged(LinkOption? value) => OnPropertyChanged(nameof(EffectiveValue));

    partial void OnLinkToAddChanged(LinkOption? value)
    {
        if (value is null) return;
        Items.Add(new ListItemChip(value.Uid, value.Name, false));
        LinkToAdd = null;
        ItemsChanged();
    }

    /// <summary>
    /// Adds the typed item (Enter, or the Add button); several items can be typed separated by ";" or new lines (and
    /// "," for numbers on a computer whose decimal mark is a point). Numbers are stored with a point.
    /// </summary>
    [RelayCommand]
    private void AddItem()
    {
        var typed = Field.NumericItems
            ? NumberText.SplitTypedList(NewItem, CultureInfo.CurrentCulture).Select(i => NumberText.NormaliseTyped(i, CultureInfo.CurrentCulture))
            : ReferenceModelSchema.SplitList(NewItem);
        foreach (var item in typed)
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
        OnPropertyChanged(nameof(CanAddLink));
        OnPropertyChanged(nameof(EffectiveValue));
    }

    private ListItemChip ChipFor(string item)
    {
        if (Field.Kind != ReferenceFieldKind.Link)
            return new ListItemChip(item, Field.NumericItems ? NumberText.ForDisplay(item, CultureInfo.CurrentCulture) : item, false);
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
            if (IsLinkOne) return SelectedLink?.Uid ?? Value.NullIfBlank();
            if (Field.Kind == ReferenceFieldKind.Number)
            {
                var text = Value == _shownNumber ? _storedNumber : Value is null ? null : NumberText.NormaliseTyped(Value, CultureInfo.CurrentCulture);
                return text.NullIfBlank();
            }
            var v = IsChoice ? SelectedOption : Value;
            return string.IsNullOrWhiteSpace(v) || v == NotSpecified ? null : v.Trim();
        }
    }
}

public sealed record ReferenceFieldSection(string Name, IReadOnlyList<ReferenceFieldEditor> Fields)
{
    public string Header => Name.ToUpperInvariant();
}
