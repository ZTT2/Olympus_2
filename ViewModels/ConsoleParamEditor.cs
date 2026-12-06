using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// One value on a console card in the editor: shown in the console's words and unit (GE MR bandwidth in ±kHz, Siemens CT
/// FoV in mm), stored once in physical units. A value not typed again is saved exactly as stored. It hides when the console
/// would (MR TI without an inversion pulse, CT pitch on a sequence scan), and a value whose unit needs another one first
/// (GE MR bandwidth needs the base resolution) waits for it.
/// </summary>
public sealed partial class ConsoleParamEditor : ObservableObject
{
    public const string NotSet = "—";

    private readonly Action<ConsoleParamEditor> _changed;
    private readonly Func<ConsoleValues> _context;
    private readonly ConsoleCatalogue _catalogue;
    private readonly Dictionary<string, string> _shownToStored = new(StringComparer.OrdinalIgnoreCase);
    private bool _refreshing;

    public ConsoleParamEditor(ConsoleEntry entry, string? stored, ConsoleCatalogue catalogue, Action<ConsoleParamEditor> changed, Func<ConsoleValues> context)
    {
        Entry = entry;
        Stored = stored.NullIfBlank();
        _catalogue = catalogue;
        _changed = changed;
        _context = context;
        var options = new List<string> { NotSet };
        foreach (var choice in Param.Choices ?? Array.Empty<string>())
        {
            var shown = entry.Names is null ? choice : entry.Names.GetValueOrDefault(choice);
            if (shown is null || !_shownToStored.TryAdd(shown, choice)) continue;
            options.Add(shown);
        }

        // A stored value this console has no name for still shows (copied from another make), and can be changed.
        if (Param.Kind == ConsoleParamKind.Choice && Stored is { } s && ShownOf(s) is null)
        {
            _shownToStored[s] = s;
            options.Add(s);
        }

        Options = options;
        _selectedOption = Stored is null ? NotSet : ShownOf(Stored) ?? NotSet;
        // A tick box is ticked unless the choice is Off: not set, or another make's modulation, counts as on, as the scan's rules do.
        _isOn = entry.AsCheckBox
            ? !string.Equals(Stored, ConsoleValues.Off, StringComparison.OrdinalIgnoreCase)
            : string.Equals(Stored, ConsoleValues.On, StringComparison.OrdinalIgnoreCase);
    }

    public ConsoleEntry Entry { get; }
    public ConsoleParam Param => Entry.Param;
    public string Key => Param.Key;

    /// <summary>What is saved: the value in physical units, or null.</summary>
    public string? Stored { get; private set; }

    public string Label => Entry.Text;
    public string? Unit => Entry.UnitText;
    public string? Placeholder => IsLocked ? LockText : Entry.Hint ?? Param.Hint;

    /// <summary>The console's name and the stored one, when they differ ("Fat Sat (Fat suppression)").</summary>
    public string Tip => Entry.Label is { } own && own != Param.Label ? $"{own} ({Param.Label})" : Param.Label;

    public bool IsTextBox => Param.Kind is ConsoleParamKind.Number or ConsoleParamKind.Text or ConsoleParamKind.Duration;
    public bool IsChoice => Param.Kind == ConsoleParamKind.Choice && !Entry.AsCheckBox;
    public bool IsToggle => Param.Kind == ConsoleParamKind.Toggle || Entry.AsCheckBox;
    public IReadOnlyList<string> Options { get; }

    [ObservableProperty] private string? _text;
    [ObservableProperty] private string _selectedOption;
    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private bool _isShown = true;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Placeholder))] private bool _isLocked;
    [ObservableProperty] private string? _lockText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasError))] private string? _error;

    public bool HasError => Error is not null;

    private string? ShownOf(string stored) => Entry.Names is null
        ? Param.Choices?.FirstOrDefault(c => string.Equals(c, stored, StringComparison.OrdinalIgnoreCase))
        : Entry.Names.TryGetValue(stored, out var n) ? n : null;

    /// <summary>Shows the stored value in the console's unit, for the scan's values as they are now.</summary>
    public void Refresh(ConsoleValues context)
    {
        if (!IsTextBox) return;
        var locked = Entry.Convert is { } c && !c.Ready(context);
        IsLocked = locked;
        LockText = locked ? "Needs " + string.Join(" and ", Entry.Convert!.Needs.Select(NeedName)) : null;

        // A mistyped value keeps its text so it can be put right, unless it is hidden or waits for another value: then the
        // console shows what is stored again, and the mistake no longer stands in the way of saving.
        if (Error is not null && IsShown && !locked) return;
        Error = null;
        _refreshing = true;
        Text = locked ? null : Shown(context);
        _refreshing = false;
    }

    /// <summary>
    /// Keeps the value as the console shows it when a value it depends on changes (a GE MR console keeps ±kHz when the matrix
    /// changes; a Philips one keeps the voxel size when the FoV does), storing it again. True when what is stored changed.
    /// </summary>
    public bool Restate(ConsoleValues context)
    {
        if (Entry.Convert is not { } c || Stored is null || Error is not null || IsLocked || !c.Ready(context)) return false;
        if (Text.NullIfBlank() is not { } shown || NumberText.ParseTyped(shown, CultureInfo.CurrentCulture).Value is not { } v) return false;
        var value = c.Store(v, context);
        if (!double.IsFinite(value) || ConsoleText.Stored(value) == Stored) return false;
        Stored = ConsoleText.Stored(value);
        return true;
    }

    private string NeedName(string key) =>
        key == ConsoleValues.FieldStrength ? "the field strength" : _catalogue.Has(key) ? _catalogue.Get(key).Label.ToLowerInvariant() : key;

    private string? Shown(ConsoleValues context)
    {
        if (Stored is null) return null;
        switch (Param.Kind)
        {
            case ConsoleParamKind.Duration:
                return ReferenceModelSchema.TryParseNumber(Stored, out var seconds) ? ConsoleText.Clock(seconds) : Stored;
            case ConsoleParamKind.Number when Entry.Convert is { } c:
                if (!ReferenceModelSchema.TryParseNumber(Stored, out var value)) return Stored;
                var shown = c.Show(value, context);
                return double.IsFinite(shown) ? shown.ToString(c.Format, CultureInfo.CurrentCulture) : null;
            case ConsoleParamKind.Number:
                return NumberText.ForDisplay(Stored, CultureInfo.CurrentCulture);
            default:
                return Stored;
        }
    }

    partial void OnTextChanged(string? value)
    {
        if (_refreshing) return;
        Error = null;
        var typed = value.NullIfBlank();
        if (typed is null) Stored = null;
        else
            switch (Param.Kind)
            {
                case ConsoleParamKind.Duration:
                    if (ConsoleText.ParseClock(typed) is { } seconds) Stored = ConsoleText.Stored(seconds);
                    else Error = $"{Label}: type the time as m:ss, e.g. 3:29.";
                    break;
                case ConsoleParamKind.Number when Entry.Convert is { } c && !c.Ready(_context()):
                    Error = $"{Label}: type the {string.Join(" and ", c.Needs.Select(NeedName))} first.";
                    break;
                case ConsoleParamKind.Number when Entry.Convert is { } c:
                    var n = NumberText.ParseTyped(typed, CultureInfo.CurrentCulture).Value;
                    var stored = n is { } v ? c.Store(v, _context()) : double.NaN;
                    if (double.IsFinite(stored)) Stored = ConsoleText.Stored(stored);
                    else Error = $"{Label}: {typed} is not a number.";
                    break;
                case ConsoleParamKind.Number:
                    if (NumberText.ParseTyped(typed, CultureInfo.CurrentCulture).IsValid) Stored = NumberText.NormaliseTyped(typed, CultureInfo.CurrentCulture);
                    else Error = $"{Label}: {typed} is not a number.";
                    break;
                default:
                    Stored = typed;
                    break;
            }

        _changed(this);
    }

    partial void OnSelectedOptionChanged(string value)
    {
        if (_refreshing) return;
        // A list being taken down pushes null into its selection: that is not a choice, so the choice stored shows again.
        if (value is null)
        {
            _refreshing = true;
            SelectedOption = Stored is null ? NotSet : ShownOf(Stored) ?? Stored;
            _refreshing = false;
            return;
        }

        Stored = value == NotSet ? null : _shownToStored.GetValueOrDefault(value, value);
        _changed(this);
    }

    partial void OnIsOnChanged(bool value)
    {
        // A choice shown as a tick box stores its console's own choice when ticked (CARE Dose4D ticked: "CARE Dose4D").
        Stored = !value ? ConsoleValues.Off : Entry.AsCheckBox ? Entry.CheckedValue ?? ConsoleValues.On : ConsoleValues.On;
        _changed(this);
    }
}

/// <summary>One sub-tab of a card in the editor: its values in the console's two columns.</summary>
public sealed record ConsoleTabView(string Name, IReadOnlyList<ConsoleParamEditor> Left, IReadOnlyList<ConsoleParamEditor> Right)
{
    public override string ToString() => Name;
}

/// <summary>One card in the editor (Routine, Contrast...), with its sub-tabs.</summary>
public sealed partial class ConsoleCardView : ObservableObject
{
    public ConsoleCardView(ConsoleCard card, IReadOnlyList<ConsoleTabView> tabs)
    {
        Card = card;
        Tabs = tabs;
        _selectedTab = tabs.FirstOrDefault();
    }

    public ConsoleCard Card { get; }
    public string Name => Card.Name;
    public IReadOnlyList<ConsoleTabView> Tabs { get; }

    /// <summary>A card with one sub-tab shows no sub-tab row.</summary>
    public bool HasSubTabs => Tabs.Count > 1;

    [ObservableProperty] private ConsoleTabView? _selectedTab;
    private bool _keeping;

    // A tab row being taken down (another scan picked) pushes null into its selection: keep the tab that was open.
    partial void OnSelectedTabChanged(ConsoleTabView? oldValue, ConsoleTabView? newValue)
    {
        if (newValue is not null || oldValue is null || _keeping) return;
        _keeping = true;
        SelectedTab = oldValue;
        _keeping = false;
    }

    public override string ToString() => Name;
}

/// <summary>
/// A set of values on a console's cards in the editor (an MR scan, a CT scan, a CT recon job): the values above the cards,
/// the cards and sub-tabs the values decide to show, and those below. Values the layout doesn't show (another make's) are
/// kept as they are when it is saved.
/// </summary>
public abstract partial class ConsoleForm : ObservableObject
{
    private readonly Dictionary<string, string?> _hidden;
    private readonly IReadOnlyDictionary<string, Func<string?>> _outside;
    private readonly Action _changed;

    /// <param name="values">The stored values; null for new.</param>
    /// <param name="layout">The console whose cards to show.</param>
    /// <param name="outside">Values from outside these (the MR protocol's field strength), read when needed.</param>
    /// <param name="changed">Called when a value changes.</param>
    protected ConsoleForm(IReadOnlyDictionary<string, string?>? values, ConsoleLayout layout, IReadOnlyDictionary<string, Func<string?>>? outside, Action changed)
    {
        Layout = layout;
        _outside = outside ?? new Dictionary<string, Func<string?>>();
        _changed = changed;
        values ??= new Dictionary<string, string?>();
        var keys = layout.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        _hidden = values.Where(v => !keys.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
        Editors = layout.Keys.ToDictionary(k => k,
            k => new ConsoleParamEditor(layout.Entry(k), values.TryGetValue(k, out var v) ? v : null, layout.Catalogue, OnChanged, Context),
            StringComparer.OrdinalIgnoreCase);
        Above = layout.Above.Select(k => Editors[k]).ToList();
        Below = layout.Below.Select(k => Editors[k]).ToList();
        AllCards = layout.Cards.Select(c => new ConsoleCardView(c,
            c.Tabs.Select(t => new ConsoleTabView(t.Name, t.Left.Select(k => Editors[k]).ToList(), t.Right.Select(k => Editors[k]).ToList())).ToList())).ToList();
        Refresh(null);
        SelectedCard = VisibleCards.FirstOrDefault();
    }

    public ConsoleLayout Layout { get; }
    public IReadOnlyDictionary<string, ConsoleParamEditor> Editors { get; }

    /// <summary>The values above the cards (the scan's name and type).</summary>
    public IReadOnlyList<ConsoleParamEditor> Above { get; }

    /// <summary>The values below the cards (notes).</summary>
    public IReadOnlyList<ConsoleParamEditor> Below { get; }

    public IReadOnlyList<ConsoleCardView> AllCards { get; }

    /// <summary>The cards these values have now (an MR diffusion scan also has its diffusion card).</summary>
    public ObservableCollection<ConsoleCardView> VisibleCards { get; } = new();

    [ObservableProperty] private ConsoleCardView? _selectedCard;
    private bool _keeping;

    // A card row being taken down (another scan picked) pushes null into its selection: keep the card that was open.
    partial void OnSelectedCardChanged(ConsoleCardView? oldValue, ConsoleCardView? newValue)
    {
        if (newValue is null && oldValue is not null && !_keeping && VisibleCards.Contains(oldValue))
        {
            _keeping = true;
            SelectedCard = oldValue;
            _keeping = false;
            return;
        }

        OnCardChanged();
    }

    /// <summary>Called when another card is picked.</summary>
    protected virtual void OnCardChanged()
    {
    }

    public string? Value(string key) => Editors.TryGetValue(key, out var e) ? e.Stored : _hidden.GetValueOrDefault(key);

    /// <summary>The values as typed so far, with the hidden ones and those from outside.</summary>
    protected ConsoleValues Context()
    {
        var values = new Dictionary<string, string?>(_hidden, StringComparer.OrdinalIgnoreCase);
        if (Editors is not null)
            foreach (var e in Editors.Values) values[e.Key] = e.Stored;
        foreach (var (key, value) in _outside) values[key] = value();
        return new ConsoleValues(values);
    }

    /// <summary>Whether a card shows for these values (its own rule, unless a form says more).</summary>
    protected virtual bool Shows(ConsoleCard card, ConsoleValues values) => card.ShowWhen?.Invoke(values) ?? true;

    private void OnChanged(ConsoleParamEditor source)
    {
        // Values shown in a unit that depends on the one typed keep what the console shows (and again for those that
        // depend on them: on a Philips MR console the FoV sets the matrix, which sets the phase voxel).
        var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { source.Key };
        var restated = new HashSet<ConsoleParamEditor> { source };
        if (source.Error is null)
            for (var more = true; more;)
            {
                more = false;
                foreach (var e in Editors.Values)
                {
                    if (restated.Contains(e) || e.Entry.Convert is not { } c || !c.Needs.Any(changed.Contains)) continue;
                    restated.Add(e);
                    if (!e.Restate(Context())) continue;
                    changed.Add(e.Key);
                    more = true;
                }
            }

        Refresh(source);
        _changed();
    }

    /// <summary>Hides and shows values and cards as the console would, and shows values in units that depend on others again.</summary>
    public void Refresh(ConsoleParamEditor? source)
    {
        var v = Context();
        foreach (var e in Editors.Values)
        {
            e.IsShown = e.Param.ShowWhen?.Invoke(v) ?? true;
            if (e != source) e.Refresh(v);
        }

        var visible = AllCards.Where(c => Shows(c.Card, v)).ToList();
        if (!visible.SequenceEqual(VisibleCards))
        {
            var selected = SelectedCard;
            VisibleCards.Clear();
            foreach (var c in visible) VisibleCards.Add(c);
            SelectedCard = selected is not null && visible.Contains(selected) ? selected : visible.FirstOrDefault();
        }

        OnRefreshed();
    }

    /// <summary>Called after the values changed and the cards were shown again (for titles and headers).</summary>
    protected virtual void OnRefreshed()
    {
    }

    /// <summary>Opens the card and sub-tab of these names, when these values have them (keeps the place when another scan is picked).</summary>
    public void Open(string? card, string? tab)
    {
        if (VisibleCards.FirstOrDefault(c => c.Name == card) is not { } c) return;
        SelectedCard = c;
        if (c.Tabs.FirstOrDefault(t => t.Name == tab) is { } t) c.SelectedTab = t;
    }

    /// <summary>The values as typed (and another make's, kept).</summary>
    public Dictionary<string, string?> ToValues()
    {
        var values = new Dictionary<string, string?>(_hidden, StringComparer.OrdinalIgnoreCase);
        foreach (var e in Editors.Values) values[e.Key] = e.Stored;
        return values;
    }

    /// <summary>Some value shown is typed in a way that can't be stored.</summary>
    public bool HasMistakes => Editors.Values.Any(e => e.IsShown && e.Error is not null);

    /// <summary>The first mistake shown, or null; opens the card that shows it.</summary>
    protected string? FirstMistake()
    {
        foreach (var card in VisibleCards)
        foreach (var tab in card.Tabs)
            if (tab.Left.Concat(tab.Right).FirstOrDefault(e => e.IsShown && e.Error is not null) is { } bad)
            {
                SelectedCard = card;
                card.SelectedTab = tab;
                return bad.Error;
            }

        // Only what can be seen and put right counts: the values above and below the cards.
        return Above.Concat(Below).FirstOrDefault(e => e.IsShown && e.Error is not null)?.Error;
    }
}
