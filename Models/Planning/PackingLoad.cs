using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Planning;

/// <summary>One line of the packing list with its Loaded tick: an instrument from the visit packing list, or an extra (cables, batteries).</summary>
/// <param name="Key">Stable key of the line within the visit, for its tick ("i:CT kit:12", "x:Spare batteries").</param>
/// <param name="Group">The kit name, or <see cref="PackingLoad.ExtrasGroup"/>.</param>
public sealed record PackingLoadItem(string Key, string Group, string Name, string StateText, string Tone, bool IsProblem)
{
    public bool IsExtra => Key.StartsWith(PackingLoad.ExtraPrefix, StringComparison.Ordinal);
}

/// <summary>
/// The packing list ticked at loading (TEQ.07, Test Equipment, Packing List): the visit packing list (shared block #14, <see cref="VisitPackingList"/>) plus the extras
/// that go with every kit (cables, batteries, chargers), each line ticked at loading. The ticks are <see cref="PackingLoadTicks"/>.
/// </summary>
public static class PackingLoad
{
    public const string ExtrasGroup = "Also pack";
    internal const string ExtraPrefix = "x:";

    /// <summary>What goes with every kit, after its instruments.</summary>
    public static IReadOnlyList<string> StandardExtras { get; } = ["Cables and connectors", "Spare batteries", "Chargers and power leads"];

    /// <summary>The lines: the packing list's lines in its order, then the extras.</summary>
    public static List<PackingLoadItem> Items(IEnumerable<PackingLine> lines, IEnumerable<string>? extras = null)
    {
        var items = lines.Select(l => new PackingLoadItem($"i:{l.KitName}:{l.InstrumentId.ToString(CultureInfo.InvariantCulture)}",
            l.KitName, l.InstrumentName, l.StateText, l.Tone, l.IsProblem)).ToList();
        if (items.Count == 0) return items;
        items.AddRange((extras ?? StandardExtras).Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(e => new PackingLoadItem(ExtraPrefix + e, ExtrasGroup, e, string.Empty, "Neutral", false)));
        return items;
    }

    /// <summary>The key of a visit's ticks: its task and day ("12:2026-06-10"), so a moved visit starts a fresh list.</summary>
    public static string VisitKey(int taskId, DateTime day) =>
        $"{taskId.ToString(CultureInfo.InvariantCulture)}:{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    /// <summary>"4 of 9 loaded, 1 needs attention"; "Everything is loaded".</summary>
    public static string Progress(IReadOnlyCollection<PackingLoadItem> items, Func<PackingLoadItem, bool> isTicked)
    {
        if (items.Count == 0) return "Nothing to pack: no kit is set up for these units' modalities.";
        var ticked = items.Count(isTicked);
        var problems = items.Count(i => i.IsProblem);
        var head = ticked == items.Count ? "Everything is loaded" : $"{ticked} of {items.Count} loaded";
        return problems == 0 ? head : $"{head}, {problems} need{(problems == 1 ? "s" : "")} attention";
    }
}

/// <summary>
/// One account's packing ticks (TEQ.07), per visit (<see cref="PackingLoad.VisitKey"/>): local to this computer, never synced
/// (<c>Services.PackingLoadStore</c>). Keeps the latest <see cref="MaxVisits"/> visits.
/// </summary>
public sealed class PackingLoadTicks
{
    public const int MaxVisits = 40;

    /// <summary>Visit key to the keys of the ticked lines.</summary>
    public Dictionary<string, List<string>> Visits { get; set; } = new();

    public bool IsTicked(string visitKey, string itemKey) =>
        Visits.TryGetValue(visitKey, out var keys) && keys.Contains(itemKey, StringComparer.Ordinal);

    /// <summary>Ticks or clears a line; drops the oldest visits beyond <see cref="MaxVisits"/>.</summary>
    public void Set(string visitKey, string itemKey, bool ticked)
    {
        if (!Visits.TryGetValue(visitKey, out var keys)) Visits[visitKey] = keys = new List<string>();
        keys.RemoveAll(k => string.Equals(k, itemKey, StringComparison.Ordinal));
        if (ticked) keys.Add(itemKey);
        if (keys.Count == 0) Visits.Remove(visitKey);
        if (Visits.Count <= MaxVisits) return;
        foreach (var old in Visits.Keys.OrderBy(DayOf).ThenBy(k => k, StringComparer.Ordinal).Take(Visits.Count - MaxVisits).ToList())
            Visits.Remove(old);
    }

    private static string DayOf(string visitKey) => visitKey[(visitKey.IndexOf(':') + 1)..];
}
