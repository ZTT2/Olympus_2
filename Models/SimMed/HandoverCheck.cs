using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>The team's SBAR handover at the end of a scenario (SMD.07): situation, background, assessment, recommendation.</summary>
public sealed record SbarHandover(string Situation, string Background, string Assessment, string Recommendation)
{
    public string AllText => string.Join(" ", Situation, Background, Assessment, Recommendation);

    public bool IsEmpty => string.IsNullOrWhiteSpace(AllText);

    /// <summary>"S: … B: … A: … R: …" for the event log.</summary>
    public override string ToString() =>
        $"S: {Situation.Trim()} B: {Background.Trim()} A: {Assessment.Trim()} R: {Recommendation.Trim()}";
}

/// <summary>One thing the handover should mention and whether it does.</summary>
public sealed record HandoverItem(string Group, string Name, bool Mentioned);

/// <summary>
/// Checks an SBAR handover against the run's log (SMD.07, pure): the vitals (heart rate, pressure, saturation, breathing),
/// every drug and intervention the team gave, and every result still pending. A word match, case-insensitive: generous on
/// purpose (the instructor debriefs the rest).
/// </summary>
public static class HandoverCheck
{
    private static readonly (string Name, string[] Words)[] Vitals =
    [
        ("Heart rate", ["heart rate", "hr", "pulse", "tachy", "brady"]),
        ("Blood pressure", ["blood pressure", "bp", "pressure", "systolic", "hypotens", "hypertens", "map"]),
        ("Oxygen saturation", ["spo2", "sats", "saturation", "sat ", "oxygen", "hypox"]),
        ("Breathing", ["resp", "rr", "breathing", "airway", "ventilat"]),
    ];

    /// <summary>The items a handover should cover after these events, with <paramref name="pending"/> results still out.</summary>
    public static IReadOnlyList<HandoverItem> Check(SbarHandover handover, IReadOnlyList<SimEvent> events, IEnumerable<string> pending)
    {
        var text = " " + handover.AllText.ToLowerInvariant() + " ";
        var items = Vitals.Select(v => new HandoverItem("Vitals", v.Name, v.Words.Any(w => Has(text, w)))).ToList();
        var bleedControls = Enum.GetValues<BleedControl>().Where(c => c != BleedControl.None).Select(BleedSites.Key).ToHashSet();
        var treatments = events.Where(e => e.ActionKey is { } k
                                           && (SimDrugs.Find(k) is not null || Interventions.FindByKey(k) is not null || bleedControls.Contains(k)))
            .Select(e => e.ActionKey!).Distinct().ToList();
        items.AddRange(treatments.Select(k => new HandoverItem("Treatment", SimActions.Name(k), Mentions(text, SimActions.Name(k), k))));
        items.AddRange(pending.Distinct().Select(p => new HandoverItem("Pending", p, Mentions(text, p, p))));
        return items;
    }

    /// <summary>"7 of 10 covered" with the missing ones named.</summary>
    public static string Summary(IReadOnlyList<HandoverItem> items)
    {
        var missing = items.Where(i => !i.Mentioned).Select(i => i.Name).ToList();
        var line = $"{items.Count - missing.Count} of {items.Count} covered";
        return missing.Count == 0 ? line + "." : line + "; not mentioned: " + string.Join(", ", missing) + ".";
    }

    // A word inside a longer word counts for the stems ("tachy"), whole words for the short ones ("hr", "bp").
    private static bool Has(string text, string word) => word.Length <= 3
        ? text.Contains(" " + word + " ", StringComparison.Ordinal) || text.Contains(" " + word + ",", StringComparison.Ordinal)
          || text.Contains(" " + word + ".", StringComparison.Ordinal) || text.Contains(" " + word + ":", StringComparison.Ordinal)
        : text.Contains(word, StringComparison.Ordinal);

    /// <summary>The name's first word of four letters or more (or the key) appears in the text.</summary>
    private static bool Mentions(string text, string name, string key)
    {
        var words = name.ToLowerInvariant().Split([' ', ',', '(', ')', '/', '-'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4).ToList();
        return words.Count > 0 ? words.Any(w => text.Contains(w, StringComparison.Ordinal)) : text.Contains(key.ToLowerInvariant(), StringComparison.Ordinal);
    }
}
