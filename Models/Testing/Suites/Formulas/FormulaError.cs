using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// One problem in a formula (spec §4.5): a code (F1xx parse, F2xx validate, E3xx evaluate), a message, where it
/// starts in the formula text, how long it is, and an optional "did you mean" suggestion.
/// </summary>
public sealed record FormulaError(string Code, string Message, int Start, int Length, string? Suggestion = null)
{
    /// <summary>For E307: the name of the test the physicist marked as not performed (the original source), else null.</summary>
    public string? NotPerformedSource { get; init; }

    /// <summary>E307: a test needs <paramref name="source"/>, which was not performed (<c>source.Name</c> is the marked test).</summary>
    public static FormulaError NotPerformed(TestOutcome source, int start, int length) =>
        new("E307", $"Not performed: needs \"{source.Name}\", which was not performed", start, length) { NotPerformedSource = source.Name };

    /// <summary>The code and message, as shown in the problems list.</summary>
    public override string ToString() => $"{Code} {Message}";

    /// <summary>True for an evaluation error (E3xx), which makes a test Incomplete.</summary>
    public bool IsEvaluation => Code.StartsWith('E');

    /// <summary>The closest name within an edit distance of 2, or null (spec §4.5).</summary>
    public static string? Suggest(string name, IEnumerable<string> candidates)
    {
        string? best = null;
        var bestDistance = 3;
        foreach (var candidate in candidates)
        {
            if (string.Equals(candidate, name, StringComparison.Ordinal)) continue;
            var distance = IsAbbreviation(name, candidate) ? 1 : Distance(name, candidate);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>True when <paramref name="name"/> (3 or more letters) can be made from the candidate by dropping letters: avg → average.</summary>
    private static bool IsAbbreviation(string name, string candidate)
    {
        if (name.Length < 3 || name.Length >= candidate.Length) return false;
        var at = 0;
        foreach (var c in candidate)
        {
            if (char.ToLowerInvariant(c) == char.ToLowerInvariant(name[at]) && ++at == name.Length) return true;
        }

        return false;
    }

    /// <summary>Levenshtein distance, case-insensitive.</summary>
    public static int Distance(string a, string b)
    {
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) previous[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    internal static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
