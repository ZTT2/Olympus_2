using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>
/// One filter chip of a <see cref="FilterBarState"/> (standards S2, glossary: Filter bar). Two kinds:
/// <list type="bullet">
/// <item>An on/off chip (no <see cref="Options"/>): "Overdue 2", "Retired". A click turns it on or off.</item>
/// <item>A choice chip (with <see cref="Options"/>): "Modality" that becomes "Modality: CT" once a value is picked from its menu.</item>
/// </list>
/// An active chip shows a remove mark (x) and <see cref="RemoveCommand"/> turns it off. <see cref="Count"/> is the number of rows the
/// chip would show; null hides it (never show 0 before the number is known, S7). <see cref="Tone"/> colours a chip that needs
/// attention (Bad for "Expired 1", Warn for "Due soon").
/// </summary>
public sealed partial class FilterChip : ObservableObject
{
    private readonly IReadOnlyList<FilterChipOption>? _choices;

    /// <summary>A choice chip whose values are not what the user reads (a site group's key and its name, indented by level).</summary>
    public FilterChip(string key, string label, IReadOnlyList<FilterChipOption> choices) : this(key, label, choices.Select(c => c.Value)) => _choices = choices;

    /// <summary>The tones a chip may take (the status pill's names).</summary>
    public const string Neutral = "Neutral", Warn = "Warn", Bad = "Bad";

    /// <param name="key">The chip's name in saved views and in <see cref="FilterQuery"/>; never shown.</param>
    /// <param name="label">What the chip says: "Overdue", "Modality".</param>
    /// <param name="options">For a choice chip, the values its menu offers; null or empty makes an on/off chip.</param>
    public FilterChip(string key, string label, IEnumerable<string>? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = key;
        Label = label ?? string.Empty;
        Options = options?.Where(o => !string.IsNullOrWhiteSpace(o)).Distinct(StringComparer.Ordinal).ToList() ?? [];
    }

    /// <summary>The chip's name in saved views and queries (a page may reuse an older filter name, such as "ShowRetired").</summary>
    public string Key { get; }

    public string Label { get; }

    /// <summary>The values of a choice chip, in menu order; empty for an on/off chip.</summary>
    public IReadOnlyList<string> Options { get; }

    /// <summary>The values with the words the menu shows for them.</summary>
    public IReadOnlyList<FilterChipOption> Choices => _choices ?? Options.Select(o => new FilterChipOption(o, o)).ToList();

    /// <summary>The words of the picked value; null for any.</summary>
    public string? ValueText => Value is null ? null : _choices?.FirstOrDefault(c => c.Value == Value)?.Text ?? Value;

    /// <summary>A choice chip (a value picked from a menu) rather than an on/off chip.</summary>
    public bool IsChoice => Options.Count > 0;

    /// <summary>The chip filters now: an on/off chip is on, or a choice chip has a value.</summary>
    [ObservableProperty] private bool _isActive;

    /// <summary>A choice chip's picked value (one of <see cref="Options"/>), or null for any.</summary>
    [ObservableProperty] private string? _value;

    /// <summary>How many rows the chip would show; null hides the number.</summary>
    [ObservableProperty] private int? _count;

    /// <summary>Neutral (the default), Warn or Bad.</summary>
    [ObservableProperty] private string _tone = Neutral;

    /// <summary>Raised when the chip turns on or off or its value changes (the bar re-filters).</summary>
    internal event Action<FilterChip>? Changed;

    /// <summary>The chip's words: the label, or "Label: value" for a choice chip with a value.</summary>
    public string Text => IsChoice && ValueText is { } value ? $"{Label}: {value}" : Label;

    public string? CountText => Count?.ToString(CultureInfo.CurrentCulture);

    public bool HasCount => Count is not null;

    public bool IsBad => Tone == Bad;

    public bool IsWarn => Tone == Warn;

    /// <summary>Turns the chip off (the x on an active chip).</summary>
    [RelayCommand]
    private void Remove()
    {
        Value = null;
        IsActive = false;
    }

    /// <summary>A choice chip's menu: picks <paramref name="option"/>; null (Any) or a value it does not offer clears it.</summary>
    [RelayCommand]
    public void Choose(string? option) => Value = option is not null && Options.Contains(option) ? option : null;

    partial void OnIsActiveChanged(bool value)
    {
        if (!value && IsChoice && Value is not null)
        {
            Value = null;   // raises Changed once
            return;
        }

        Changed?.Invoke(this);
    }

    partial void OnValueChanged(string? value)
    {
        OnPropertyChanged(nameof(Text));
        if (!IsChoice) return;
        var active = value is not null;
        if (active != IsActive) IsActive = active;   // raises Changed
        else Changed?.Invoke(this);
    }

    partial void OnCountChanged(int? value)
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HasCount));
    }

    partial void OnToneChanged(string value)
    {
        OnPropertyChanged(nameof(IsBad));
        OnPropertyChanged(nameof(IsWarn));
    }
}

/// <summary>One value of a choice chip: what is stored, the words for it, and its level in a tree (1: at the top).</summary>
public sealed record FilterChipOption(string Value, string Text, int Level = 1);

/// <summary>
/// One view mode of a filter bar's view switch (List, Timeline): the segment's name and whether it is the one shown. Choosing it
/// sets <see cref="FilterBarState.ViewMode"/>.
/// </summary>
public sealed partial class ViewModeOption : ObservableObject
{
    private readonly FilterBarState _owner;

    internal ViewModeOption(FilterBarState owner, string name)
    {
        _owner = owner;
        Name = name;
    }

    public string Name { get; }

    /// <summary>This mode is shown; setting it true switches the bar's <see cref="FilterBarState.ViewMode"/> to it.</summary>
    [ObservableProperty] private bool _isSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        if (value) _owner.ViewMode = Name;
        else if (_owner.ViewMode == Name) IsSelected = true;   // a mode is left only by choosing another
    }
}

/// <summary>
/// The filters of a <see cref="FilterBarState"/> at one moment, safe to read off the UI thread: the applied search, its words, the
/// on/off chips that are on and the choice chips' values by key. <see cref="Matches"/> is the standard search test.
/// </summary>
public sealed record FilterQuery(string Search, IReadOnlyList<string> Terms, IReadOnlySet<string> On, IReadOnlyDictionary<string, string> Values)
{
    /// <summary>No filter at all.</summary>
    public static FilterQuery None { get; } =
        new(string.Empty, [], new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>The on/off chip <paramref name="key"/> is on.</summary>
    public bool IsOn(string key) => On.Contains(key);

    /// <summary>The choice chip <paramref name="key"/>'s value, or null for any.</summary>
    public string? ValueOf(string key) => Values.TryGetValue(key, out var value) ? value : null;

    /// <summary>
    /// The standard search test: true when every word of the search is found (case ignored) in at least one of
    /// <paramref name="fields"/>; true for an empty search. "ct siemens" finds a row with "CT 2" in one field and "Siemens" in another.
    /// </summary>
    public bool Matches(params string?[] fields) =>
        Terms.All(term => fields.Any(f => f is not null && f.Contains(term, StringComparison.CurrentCultureIgnoreCase)));
}
