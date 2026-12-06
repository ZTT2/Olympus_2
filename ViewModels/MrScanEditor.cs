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
/// One value on an MR console card in the editor: shown in the console's words and unit (GE bandwidth in ±kHz, Siemens
/// distance factor in %), stored once in physical units. A value not typed again is saved exactly as stored. It hides when
/// the console would (TI without an inversion pulse), and a value whose unit needs another one first (GE bandwidth needs
/// the base resolution) waits for it.
/// </summary>
public sealed partial class MrParamEditor : ObservableObject
{
    public const string NotSet = "—";

    private readonly Action<MrParamEditor> _changed;
    private readonly Func<MrValues> _context;
    private readonly Dictionary<string, string> _shownToStored = new(StringComparer.OrdinalIgnoreCase);
    private bool _refreshing;

    public MrParamEditor(MrEntry entry, string? stored, Action<MrParamEditor> changed, Func<MrValues> context)
    {
        Entry = entry;
        Stored = stored.NullIfBlank();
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
        if (Param.Kind == MrParamKind.Choice && Stored is { } s && ShownOf(s) is null)
        {
            _shownToStored[s] = s;
            options.Add(s);
        }

        Options = options;
        _selectedOption = Stored is null ? NotSet : ShownOf(Stored) ?? NotSet;
        _isOn = Stored == MrParameters.On;
    }

    public MrEntry Entry { get; }
    public MrParam Param => Entry.Param;
    public string Key => Param.Key;

    /// <summary>What is saved: the value in physical units, or null.</summary>
    public string? Stored { get; private set; }

    public string Label => Entry.Text;
    public string? Unit => Entry.UnitText;
    public string? Placeholder => IsLocked ? LockText : Entry.Hint ?? Param.Hint;

    /// <summary>The stored name and the console's, when they differ ("SPAIR is stored as SPAIR; GE calls it ASPIR").</summary>
    public string Tip => Entry.Label is { } own && own != Param.Label ? $"{own} ({Param.Label})" : Param.Label;

    public bool IsTextBox => Param.Kind is MrParamKind.Number or MrParamKind.Text or MrParamKind.Duration;
    public bool IsChoice => Param.Kind == MrParamKind.Choice;
    public bool IsToggle => Param.Kind == MrParamKind.Toggle;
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
    public void Refresh(MrValues context)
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
    /// Keeps the value as the console shows it when a value it depends on changes (a GE console keeps ±kHz when the matrix
    /// changes; a Philips one keeps the voxel size when the FoV does), storing it again. True when what is stored changed.
    /// </summary>
    public bool Restate(MrValues context)
    {
        if (Entry.Convert is not { } c || Stored is null || Error is not null || IsLocked || !c.Ready(context)) return false;
        if (Text.NullIfBlank() is not { } shown || NumberText.ParseTyped(shown, CultureInfo.CurrentCulture).Value is not { } v) return false;
        var value = c.Store(v, context);
        if (!double.IsFinite(value) || MrParameters.Stored(value) == Stored) return false;
        Stored = MrParameters.Stored(value);
        return true;
    }

    private static string NeedName(string key) => key == MrValues.FieldStrength ? "the field strength" : MrParameters.Get(key).Label.ToLowerInvariant();

    private string? Shown(MrValues context)
    {
        if (Stored is null) return null;
        switch (Param.Kind)
        {
            case MrParamKind.Duration:
                return ReferenceModelSchema.TryParseNumber(Stored, out var seconds) ? MrParameters.Clock(seconds) : Stored;
            case MrParamKind.Number when Entry.Convert is { } c:
                if (!ReferenceModelSchema.TryParseNumber(Stored, out var value)) return Stored;
                var shown = c.Show(value, context);
                return double.IsFinite(shown) ? shown.ToString(c.Format, CultureInfo.CurrentCulture) : null;
            case MrParamKind.Number:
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
                case MrParamKind.Duration:
                    if (MrParameters.ParseClock(typed) is { } seconds) Stored = MrParameters.Stored(seconds);
                    else Error = $"{Label}: type the time as m:ss, e.g. 3:29.";
                    break;
                case MrParamKind.Number when Entry.Convert is { } c && !c.Ready(_context()):
                    Error = $"{Label}: type the {string.Join(" and ", c.Needs.Select(NeedName))} first.";
                    break;
                case MrParamKind.Number when Entry.Convert is { } c:
                    var n = NumberText.ParseTyped(typed, CultureInfo.CurrentCulture).Value;
                    var stored = n is { } v ? c.Store(v, _context()) : double.NaN;
                    if (double.IsFinite(stored)) Stored = MrParameters.Stored(stored);
                    else Error = $"{Label}: {typed} is not a number.";
                    break;
                case MrParamKind.Number:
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
        Stored = value ? MrParameters.On : MrParameters.Off;
        _changed(this);
    }
}

/// <summary>One sub-tab of a card in the editor: its values in the console's two columns.</summary>
public sealed record MrTabView(string Name, IReadOnlyList<MrParamEditor> Left, IReadOnlyList<MrParamEditor> Right)
{
    public override string ToString() => Name;
}

/// <summary>One card in the editor (Routine, Contrast...), with its sub-tabs.</summary>
public sealed partial class MrCardView : ObservableObject
{
    public MrCardView(MrCard card, IReadOnlyList<MrTabView> tabs)
    {
        Card = card;
        Tabs = tabs;
        _selectedTab = tabs.FirstOrDefault();
    }

    public MrCard Card { get; }
    public string Name => Card.Name;
    public IReadOnlyList<MrTabView> Tabs { get; }

    /// <summary>A card with one sub-tab shows no sub-tab row.</summary>
    public bool HasSubTabs => Tabs.Count > 1;

    [ObservableProperty] private MrTabView? _selectedTab;
    private bool _keeping;

    // A tab row being taken down (another scan picked) pushes null into its selection: keep the tab that was open.
    partial void OnSelectedTabChanged(MrTabView? oldValue, MrTabView? newValue)
    {
        if (newValue is not null || oldValue is null || _keeping) return;
        _keeping = true;
        SelectedTab = oldValue;
        _keeping = false;
    }

    public override string ToString() => Name;
}

/// <summary>
/// One scan of an MR protocol in the editor (the MR scans decision): its name and sequence, then the console's cards and
/// sub-tabs with the values in its words and units, and the header a console shows (scan time, voxel size, PAT, sequence).
/// Values the layout doesn't show (another make's) are kept as they are when it is saved.
/// </summary>
public sealed partial class MrScanEditor : ObservableObject
{
    private readonly Dictionary<string, string?> _hidden;
    private readonly Func<string?> _fieldStrength;
    private readonly Action _changed;

    /// <param name="scan">The scan to edit; null for a new one.</param>
    /// <param name="layout">The console whose cards to show.</param>
    /// <param name="fieldStrength">The protocol's field strength in T, as typed (the Philips water-fat shift needs it).</param>
    /// <param name="changed">Called when a value changes.</param>
    public MrScanEditor(MrScan? scan, MrLayout layout, Func<string?> fieldStrength, Action changed)
    {
        Layout = layout;
        _fieldStrength = fieldStrength;
        _changed = changed;
        var values = scan?.Values ?? new Dictionary<string, string?>();
        var keys = layout.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        _hidden = values.Where(v => !keys.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
        Editors = layout.Keys.ToDictionary(k => k,
            k => new MrParamEditor(layout.Entry(k), values.TryGetValue(k, out var v) ? v : null, OnChanged, Context), StringComparer.OrdinalIgnoreCase);
        Above = MrCards.Above.Select(k => Editors[k]).ToList();
        Notes = Editors["notes"];
        AllCards = layout.Cards.Select(c => new MrCardView(c,
            c.Tabs.Select(t => new MrTabView(t.Name, t.Left.Select(k => Editors[k]).ToList(), t.Right.Select(k => Editors[k]).ToList())).ToList())).ToList();
        Refresh(null);
        _selectedCard = VisibleCards.FirstOrDefault();
    }

    public MrLayout Layout { get; }
    public IReadOnlyDictionary<string, MrParamEditor> Editors { get; }

    /// <summary>The scan name and sequence, above the cards.</summary>
    public IReadOnlyList<MrParamEditor> Above { get; }

    public MrParamEditor NameField => Editors["label"];
    public MrParamEditor FamilyField => Editors["family"];

    public MrParamEditor Notes { get; }
    public IReadOnlyList<MrCardView> AllCards { get; }

    /// <summary>The cards this scan has now (a diffusion scan also has its diffusion card).</summary>
    public ObservableCollection<MrCardView> VisibleCards { get; } = new();

    [ObservableProperty] private MrCardView? _selectedCard;
    private bool _keeping;

    // A card row being taken down (another scan picked) pushes null into its selection: keep the card that was open.
    partial void OnSelectedCardChanged(MrCardView? oldValue, MrCardView? newValue)
    {
        if (newValue is not null || oldValue is null || _keeping || !VisibleCards.Contains(oldValue)) return;
        _keeping = true;
        SelectedCard = oldValue;
        _keeping = false;
    }

    /// <summary>The scan's place in the protocol, from 1.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TabText))] private int _number;

    public string? Value(string key) => Editors.TryGetValue(key, out var e) ? e.Stored : _hidden.GetValueOrDefault(key);

    /// <summary>"t2_tse_sag", else the console's name for the sequence, else "Scan".</summary>
    public string Title => Value("label") ?? Layout.FamilyName(Value("family")).NullIfBlank() ?? "Scan";

    /// <summary>The scan list's text: "2. t2_tse_sag".</summary>
    public string TabText => $"{Number}. {Title}";

    /// <summary>The console header: "TA ≈ 3:29 · Voxel 0.8 × 1.0 × 3.0 mm · PAT 2 · tse".</summary>
    public string HeaderText
    {
        get
        {
            var v = Context();
            var time = MrParameters.ScanSeconds(v) is { } t ? $"{Layout.TimeLabel} {(t.Estimate ? "≈ " : "")}{MrParameters.Clock(t.Seconds)}" : null;
            // In the console's words: "GRAPPA 2", "ASSET 2", "SENSE 2".
            var pat = v["parallel"] is { } p && p != "None" && v["accel"] is { } a
                ? $"{Layout.Entry("parallel").Names?.GetValueOrDefault(p) ?? p} {NumberText.ForDisplay(a, CultureInfo.CurrentCulture)}"
                : null;
            var parts = new[] { time, MrParameters.VoxelText(v) is { } vox ? "Voxel " + vox : null, pat, Layout.FamilyName(v["family"]).NullIfBlank() };
            var text = string.Join(" · ", parts.OfType<string>());
            return text.Length == 0 ? "Type TR and the resolution to see the scan time and voxel size." : text;
        }
    }

    /// <summary>The time shown is an estimate (no time recorded).</summary>
    public bool IsTimeEstimate => MrParameters.ScanSeconds(Context()) is { Estimate: true };

    private MrValues Context()
    {
        var values = new Dictionary<string, string?>(_hidden, StringComparer.OrdinalIgnoreCase);
        if (Editors is not null)
            foreach (var e in Editors.Values) values[e.Key] = e.Stored;
        values[MrValues.FieldStrength] = _fieldStrength();
        return new MrValues(values);
    }

    private void OnChanged(MrParamEditor source)
    {
        // Values shown in a unit that depends on the one typed keep what the console shows (and again for those that
        // depend on them: on a Philips console the FoV sets the matrix, which sets the phase voxel).
        var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { source.Key };
        var restated = new HashSet<MrParamEditor> { source };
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
    public void Refresh(MrParamEditor? source)
    {
        var v = Context();
        foreach (var e in Editors.Values)
        {
            e.IsShown = e.Param.ShowWhen?.Invoke(v) ?? true;
            if (e != source) e.Refresh(v);
        }

        var visible = AllCards.Where(c => c.Card.ShowWhen?.Invoke(v) ?? true).ToList();
        if (!visible.SequenceEqual(VisibleCards))
        {
            var selected = SelectedCard;
            VisibleCards.Clear();
            foreach (var c in visible) VisibleCards.Add(c);
            SelectedCard = selected is not null && visible.Contains(selected) ? selected : visible.FirstOrDefault();
        }

        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(TabText));
        OnPropertyChanged(nameof(HeaderText));
    }

    /// <summary>Opens the card and sub-tab of these names, when this scan has them (keeps the place when another scan is picked).</summary>
    public void Open(string? card, string? tab)
    {
        if (VisibleCards.FirstOrDefault(c => c.Name == card) is not { } c) return;
        SelectedCard = c;
        if (c.Tabs.FirstOrDefault(t => t.Name == tab) is { } t) c.SelectedTab = t;
    }

    /// <summary>The scan as typed: its values (and another make's, kept).</summary>
    public MrScan ToScan()
    {
        var values = new Dictionary<string, string?>(_hidden, StringComparer.OrdinalIgnoreCase);
        foreach (var e in Editors.Values) values[e.Key] = e.Stored;
        return new MrScan(values);
    }

    /// <summary>Some value shown is typed in a way that can't be stored.</summary>
    public bool HasMistakes => Editors.Values.Any(e => e.IsShown && e.Error is not null);

    /// <summary>The first problem with what is typed in this scan, or null; opens the card that shows it.</summary>
    public string? Validate()
    {
        foreach (var card in VisibleCards)
        foreach (var tab in card.Tabs)
            if (tab.Left.Concat(tab.Right).FirstOrDefault(e => e.IsShown && e.Error is not null) is { } bad)
            {
                SelectedCard = card;
                card.SelectedTab = tab;
                return $"Scan {TabText}: {bad.Error}";
            }

        // Only what can be seen and put right counts: the name, sequence and notes above and below the cards.
        return Above.Append(Notes).FirstOrDefault(e => e.Error is not null) is { } other ? $"Scan {TabText}: {other.Error}" : null;
    }
}
