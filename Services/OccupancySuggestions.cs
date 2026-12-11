using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Services;

/// <summary>A suggested occupancy factor T and the NCRP 147 Table 4.1 area type it comes from (SHD.07).</summary>
public sealed record OccupancySuggestion(double Occupancy, string Fraction, string AreaType)
{
    /// <summary>"Suggested T = 1/5 (corridor)".</summary>
    public string Display => $"Suggested T = {Fraction} ({AreaType})";

    /// <summary>The value as typed into a T box: "0.2".</summary>
    public string OccupancyText => Occupancy.ToString("0.###", CultureInfo.CurrentCulture);
}

/// <summary>
/// Suggests an occupancy factor T from a room's name when it matches a typical NCRP 147 Table 4.1 area (SHD.07): control room,
/// office, corridor, waiting room, toilet, stairway… The suggestion is only offered; the user keeps the value they type. Pure.
/// </summary>
public static class OccupancySuggestions
{
    private sealed record Rule(double T, string Fraction, string Area, string[] Words);

    // Checked in order: the more specific words first ("corridor door" before "corridor", "unattended waiting" before "waiting").
    private static readonly Rule[] Rules =
    {
        new(1.0 / 8, "1/8", "corridor door", ["corridor door", "hall door"]),
        new(1.0 / 20, "1/20", "unattended waiting room", ["unattended waiting", "patient holding", "holding area"]),
        new(1.0 / 40, "1/40", "outdoor area, stairway or closet",
            ["stair", "elevator", "lift", "janitor", "closet", "attic", "parking", "outdoor", "outside", "drop off", "drop-off", "roof"]),
        new(1.0 / 20, "1/20", "toilet, storage or vending area",
            ["toilet", "restroom", "rest room", "washroom", "bathroom", "wc", "storage", "store room", "storeroom", "vending", "utility", "mechanical", "electrical"]),
        new(1.0 / 5, "1/5", "corridor, patient room or staff lounge",
            ["corridor", "hallway", "hall", "patient room", "ward", "lounge", "staff room", "break room", "changing", "dressing", "locker"]),
        new(1.0 / 2, "1/2", "examination or treatment room", ["exam", "treatment", "procedure", "consult"]),
        new(1, "1", "office, control room or attended area",
            ["control", "office", "reception", "waiting", "nurse", "station", "lab", "pharmacy", "reading", "x-ray room", "xray room",
             "ct room", "scan room", "workroom", "work room", "admin", "clerical", "play area"]),
    };

    /// <summary>The suggestion for a room name, or null when the name matches no typical area.</summary>
    public static OccupancySuggestion? For(string? roomName)
    {
        if (string.IsNullOrWhiteSpace(roomName)) return null;
        var name = " " + roomName.Trim().ToLowerInvariant() + " ";
        foreach (var rule in Rules)
            if (rule.Words.Any(w => Matches(name, w)))
                return new OccupancySuggestion(rule.T, rule.Fraction, rule.Area);
        return null;
    }

    /// <summary>True when <paramref name="currentText"/> already holds the suggested value (or the suggestion is null).</summary>
    public static bool Agrees(OccupancySuggestion? suggestion, double? current) =>
        suggestion is null || current is { } t && Math.Abs(t - suggestion.Occupancy) < 0.0005;

    // A word matches at a word start, so "hall" is not found in "challenge" and "wc" not in "awcx".
    private static bool Matches(string name, string word)
    {
        var at = name.IndexOf(word, StringComparison.Ordinal);
        while (at >= 0)
        {
            if (at == 0 || !char.IsLetter(name[at - 1])) return true;
            at = name.IndexOf(word, at + 1, StringComparison.Ordinal);
        }

        return false;
    }

    /// <summary>The rows of the reference (area type, T) for a hint or a table.</summary>
    public static IReadOnlyList<(string Area, string Fraction)> Reference =>
        Rules.Select(r => (r.Area, r.Fraction)).Distinct().ToList();
}
