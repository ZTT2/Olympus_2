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
    /// <summary>For E307 and E311: the name of the test that caused it (marked as not performed, or left out), else null.</summary>
    public string? NotPerformedSource { get; init; }

    /// <summary>E307: a test needs <paramref name="source"/>, which was not performed (<c>source.Name</c> is the marked test).</summary>
    public static FormulaError NotPerformed(TestOutcome source, int start, int length) =>
        new("E307", $"Not performed: needs \"{source.Name}\", which was not performed", start, length) { NotPerformedSource = source.Name };

    /// <summary>F213: <c>{x.3}</c> names a reading the input <paramref name="inputId"/> doesn't take.</summary>
    public static FormulaError ReadingNumberOutOfRange(string raw, string inputId, int readings, int start, int length) =>
        new("F213", $"{{{raw}}}: \"{inputId}\" takes {Readings(readings)}", start, length);

    /// <summary>F214: <c>{x.i}</c> outside a big operator. <paramref name="raw"/> is the text between the braces.</summary>
    public static FormulaError IndexOutsideBigOperator(string raw, int start, int length) =>
        new("F214", $"{{{raw}}} is only allowed inside sum or product", start, length);

    /// <summary>F215: <c>{unit.key}</c> with a key that isn't among the unit attributes of the suite's modality.</summary>
    public static FormulaError UnknownUnitAttribute(string key, IEnumerable<string> knownKeys, int start, int length)
    {
        var hint = Suggest(key, knownKeys);
        return new("F215", $"Unknown unit attribute {{unit.{key}}}" + (hint is null ? string.Empty : $" — did you mean {hint}?"), start, length, hint);
    }

    /// <summary>F216: a condition reads something other than a unit attribute or a suite constant.</summary>
    public static FormulaError ConditionVariableNotAllowed(int start, int length) =>
        new("F216", "A condition may only use {unit.…} and {const.…}", start, length);

    /// <summary>F217: <c>linfit(…)</c> without a valid subscript.</summary>
    public static FormulaError LinfitNeedsSubscript(int start, int length) =>
        new("F217", "linfit(…) needs _1 (slope), _2 (intercept) or _3 (r²)", start, length);

    /// <summary>E308: the formula needs reading <paramref name="needed"/> of an input that has only <paramref name="readings"/>.</summary>
    public static FormulaError TooFewReadings(string label, int readings, int needed, int start, int length) =>
        new("E308", $"\"{label}\" has {Readings(readings)}; reading {Number(needed)} is needed", start, length);

    /// <summary>E309: <c>interpolate</c> or <c>halfvalue</c> asked for a value outside the measured range.</summary>
    public static FormulaError OutsideMeasuredRange(double value, double low, double high, int start, int length) =>
        new("E309", $"The value {Number(value)} is outside the measured range {Number(low)} to {Number(high)}", start, length);

    /// <summary>E310: a test formula or limit reads a unit attribute this unit has no value for. <paramref name="label"/> is the field label.</summary>
    public static FormulaError NoUnitValue(string label, int start, int length) =>
        new("E310", $"This unit has no value for \"{label}\"", start, length);

    /// <summary>E311: a test needs <paramref name="source"/>, which its condition left out of this unit's resolved suite. Propagates like E307.</summary>
    public static FormulaError LeftOut(TestOutcome source, int start, int length) =>
        new("E311", $"Not performed: needs \"{source.Name}\", which doesn't apply to this unit", start, length) { NotPerformedSource = source.Name };

    /// <summary>E312: two inputs read together have different numbers of readings.</summary>
    public static FormulaError ReadingCountsDiffer(string firstLabel, int firstCount, string secondLabel, int secondCount, int start, int length) =>
        new("E312", $"\"{firstLabel}\" and \"{secondLabel}\" need the same number of readings ({Number(firstCount)} and {Number(secondCount)})", start, length);

    /// <summary>E313: no branch of <c>cases</c> applies and there is no <c>"otherwise"</c>.</summary>
    public static FormulaError NoCaseApplies(int start, int length) =>
        new("E313", "No case applies", start, length);

    /// <summary>The code and message, as shown in the problems list.</summary>
    public override string ToString() => $"{Code} {Message}";

    /// <summary>True for an evaluation error (E3xx), which makes a test Incomplete.</summary>
    public bool IsEvaluation => Code.StartsWith('E');

    /// <summary>True for E307 and E311, which make a test Not performed instead of Incomplete and propagate to the tests that read it.</summary>
    public bool IsNotPerformed => Code is "E307" or "E311";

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

    private static string Number(double value) => value.ToString("G6", CultureInfo.InvariantCulture);

    private static string Readings(int count) => Number(count) + (count == 1 ? " reading" : " readings");
}
