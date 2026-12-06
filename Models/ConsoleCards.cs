using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>How a console parameter is entered: a number, words, a pick from a list, a switch, or a time (m:ss).</summary>
public enum ConsoleParamKind
{
    Number,
    Text,
    Choice,
    Toggle,
    Duration
}

/// <summary>
/// One parameter of a scan as a scanner console sets it (glossary: Console card), stored once in physical units whatever the
/// console: MR TR in ms, pixel bandwidth in Hz/px; CT kV, CTDIvol in mGy, display FoV in cm. Each console's layout
/// (<see cref="ConsoleLayout"/>) shows it in its own words and units. A parameter only one make's consoles have names that
/// <see cref="Vendor"/>.
/// </summary>
public sealed record ConsoleParam(string Key, string Label, ConsoleParamKind Kind = ConsoleParamKind.Number, string? Unit = null,
    IReadOnlyList<string>? Choices = null, string? Hint = null)
{
    /// <summary>Only this make's consoles have it (Siemens, GE, Philips or Canon); null for every console.</summary>
    public string? Vendor { get; init; }

    /// <summary>Shown only when this holds for the scan's values (MR TI only with an inversion pulse, CT pitch only on a spiral); null: always.</summary>
    public Func<ConsoleValues, bool>? ShowWhen { get; init; }
}

/// <summary>A scan's values as typed so far (and values from outside it, such as the MR field strength), for the show/hide rules and the unit conversions.</summary>
public sealed partial class ConsoleValues
{
    public const string On = "On";
    public const string Off = "Off";

    private readonly IReadOnlyDictionary<string, string?> _values;

    public ConsoleValues(IReadOnlyDictionary<string, string?> values) => _values = values;

    public string? this[string key] => _values.TryGetValue(key, out var v) ? v.NullIfBlank() : null;

    public double? Num(string key) => ReferenceModelSchema.TryParseNumber(this[key], out var n) ? n : null;

    public bool Is(string key, params string[] any) => this[key] is { } v && any.Any(a => string.Equals(a, v, StringComparison.OrdinalIgnoreCase));

    public bool IsOn(string key) => Is(key, On);
}

/// <summary>Every parameter one kind of scan can hold (the MR or the CT catalogue).</summary>
public sealed class ConsoleCatalogue
{
    private readonly Dictionary<string, ConsoleParam> _byKey;

    public ConsoleCatalogue(IReadOnlyList<ConsoleParam> all)
    {
        All = all;
        _byKey = all.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ConsoleParam> All { get; }

    public ConsoleParam Get(string key) => _byKey[key];

    public bool Has(string key) => _byKey.ContainsKey(key);
}

/// <summary>Numbers and times as the console cards store and show them.</summary>
public static class ConsoleText
{
    /// <summary>A number as stored: a point, at most three decimals.</summary>
    public static string Stored(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>"3:29".</summary>
    public static string Clock(double seconds)
    {
        var s = (int)Math.Round(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    /// <summary>Reads "3:29" (m:ss) or a number of minutes ("3.5") as seconds; null when it is neither.</summary>
    public static double? ParseClock(string? text)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        if (t.Split(':') is [var m, var s] && int.TryParse(m, NumberStyles.None, CultureInfo.InvariantCulture, out var min)
                                            && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var sec) && sec < 60)
            return min * 60 + sec;
        return NumberText.ParseTyped(t, CultureInfo.CurrentCulture).Value is { } minutes && minutes >= 0 ? Math.Round(minutes * 60) : null;
    }
}

/// <summary>
/// How a console shows a stored value in its own unit: GE MR receive bandwidth in ±kHz from the pixel bandwidth, a FoV in cm
/// or mm. Some need another value first (<see cref="Needs"/>): the GE bandwidth needs the base resolution.
/// </summary>
public sealed record ConsoleConvert(Func<double, ConsoleValues, double> Show, Func<double, ConsoleValues, double> Store, string Format, params string[] Needs)
{
    /// <summary>Every value this conversion needs is there (and above zero).</summary>
    public bool Ready(ConsoleValues v) => Needs.All(k => v.Num(k) is { } n && n > 0);

    /// <summary>Stored in mm, shown in cm.</summary>
    public static readonly ConsoleConvert Cm = new((mm, _) => mm / 10, (cm, _) => cm * 10, "0.#");

    /// <summary>Stored in cm, shown in mm (CT display FoV).</summary>
    public static readonly ConsoleConvert MmFromCm = new((cm, _) => cm * 10, (mm, _) => mm / 10, "0.#");

    /// <summary>Stored in %, shown as a fraction.</summary>
    public static readonly ConsoleConvert Fraction = new((pct, _) => pct / 100, (f, _) => f * 100, "0.##");
}

/// <summary>
/// One value on a console's card: the stored parameter, in the console's words (<see cref="Label"/>, <see cref="Unit"/>), its
/// choices in the console's names (<see cref="Names"/>: stored choice → console name; a choice it lacks is not offered) and
/// the conversion to the console's unit. The layout sets <see cref="Param"/>.
/// </summary>
public sealed record ConsoleEntry(string Key, string? Label = null, string? Unit = null, ConsoleConvert? Convert = null,
    IReadOnlyDictionary<string, string>? Names = null, string? Hint = null)
{
    public ConsoleParam Param { get; init; } = null!;

    /// <summary>A choice this console shows as a tick box (Siemens CARE Dose4D): ticked unless "Off", ticking stores <see cref="CheckedValue"/>.</summary>
    public bool AsCheckBox { get; init; }

    /// <summary>What ticking <see cref="AsCheckBox"/> stores ("CARE Dose4D"); "On" when not set.</summary>
    public string? CheckedValue { get; init; }

    public string Text => Label ?? Param.Label;
    public string? UnitText => Unit ?? Param.Unit;
}

/// <summary>One sub-tab of a card: its values in two columns, as on the console.</summary>
public sealed record ConsoleTab(string Name, IReadOnlyList<string> Left, IReadOnlyList<string> Right);

/// <summary>One parameter card (Routine, Contrast...). Some appear only for some scans (Siemens MR Diff. only for diffusion).</summary>
public sealed record ConsoleCard(string Name, IReadOnlyList<ConsoleTab> Tabs)
{
    public Func<ConsoleValues, bool>? ShowWhen { get; init; }
}

/// <summary>
/// A console's cards and words (a make's, or the plain words of no make): the values shown above the cards (the scan's
/// name and type), the cards with their sub-tabs, and those shown below them (notes).
/// </summary>
public sealed record ConsoleLayout(string Name, ConsoleCatalogue Catalogue, IReadOnlyList<string> Above, IReadOnlyList<ConsoleCard> Cards,
    IReadOnlyDictionary<string, ConsoleEntry> Entries)
{
    public string TimeLabel { get; init; } = "Scan time";
    public IReadOnlyList<string> Below { get; init; } = new[] { "notes" };

    public ConsoleEntry Entry(string key) => (Entries.TryGetValue(key, out var e) ? e : new ConsoleEntry(key)) with { Param = Catalogue.Get(key) };

    /// <summary>Every value the layout shows, those above and below the cards included.</summary>
    public IReadOnlyList<string> Keys => Above.Concat(Cards.SelectMany(c => c.Tabs).SelectMany(t => t.Left.Concat(t.Right))).Concat(Below)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The console's name for a stored choice ("Turbo spin echo" is "tse" on a Siemens MR, "Helical" is "Spiral" on a Siemens CT).</summary>
    public string Shown(string key, string? stored) => stored is null ? "" : Entry(key).Names?.GetValueOrDefault(stored) ?? stored;
}

/// <summary>Short ways to write a console's cards and words.</summary>
public static class ConsoleBuild
{
    public static ConsoleTab Tab(string name, string[] left, params string[] right) => new(name, left, right);
    public static string[] L(params string[] keys) => keys;
    public static ConsoleCard Card(string name, params ConsoleTab[] tabs) => new(name, tabs);

    public static Dictionary<string, string> Names(params (string Stored, string Shown)[] names) =>
        names.ToDictionary(n => n.Stored, n => n.Shown, StringComparer.OrdinalIgnoreCase);

    public static Dictionary<string, ConsoleEntry> Entries(params ConsoleEntry[] entries) => entries.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The cards without any make's own values, for the plain layout of no make.</summary>
    public static IReadOnlyList<ConsoleCard> Plain(IEnumerable<ConsoleCard> cards, ConsoleCatalogue catalogue)
    {
        IReadOnlyList<string> Common(IEnumerable<string> keys) => keys.Where(k => catalogue.Get(k).Vendor is null).ToList();
        return cards.Select(c => c with
        {
            Tabs = c.Tabs.Select(t => t with { Left = Common(t.Left), Right = Common(t.Right) }).Where(t => t.Left.Count + t.Right.Count > 0).ToList()
        }).Where(c => c.Tabs.Count > 0).ToList();
    }
}
