using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Reads a whole row of readings out of what speech recognition heard (TST.11, dictated sequence): numbers separated by commas,
/// semicolons or the words "next", "then" or "comma" ("twelve point one, twelve point three"), digits said one by one
/// ("one two point one" is 12.1), or digits with spaces ("12.1 12.3"). Each part goes through <see cref="SpokenNumber"/>.
/// Pure.
/// </summary>
public static partial class SpokenSequence
{
    private static readonly Dictionary<string, char> Digits = new(StringComparer.Ordinal)
    {
        ["zero"] = '0', ["oh"] = '0', ["o"] = '0', ["nought"] = '0', ["one"] = '1', ["two"] = '2', ["to"] = '2', ["too"] = '2',
        ["three"] = '3', ["four"] = '4', ["for"] = '4', ["five"] = '5', ["six"] = '6', ["seven"] = '7', ["eight"] = '8', ["nine"] = '9',
    };

    [GeneratedRegex(@"[,;]|\b(?:next|then|comma)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Separator();

    /// <summary>
    /// The numbers in <paramref name="heard"/> in the order said; null when a part holds no number. A single number gives a list of one.
    /// </summary>
    public static IReadOnlyList<decimal>? Parse(string? heard)
    {
        if (string.IsNullOrWhiteSpace(heard)) return null;
        // "1,250" keeps its thousands separator: a comma between digits is not a separator.
        var text = Regex.Replace(heard.Trim().TrimEnd('.'), @"(?<=\d),(?=\d{3}\b)", string.Empty);
        var parts = Separator().Split(text).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (parts.Count == 0) return null;
        var numbers = new List<decimal>();
        foreach (var part in parts)
        {
            if (SpokenNumber.Parse(part) is { } one) numbers.Add(one);
            else if (DigitWords(part) is { } digits) numbers.Add(digits);
            else if (SpacedNumbers(part) is { } spaced) numbers.AddRange(spaced);
            else return null;
        }
        return numbers;
    }

    /// <summary>"one two point one" → 12.1: digit words, "point" or "dot", an optional leading "minus".</summary>
    private static decimal? DigitWords(string part)
    {
        var words = part.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < words.Length; i++)
        {
            var w = words[i];
            if (i == 0 && w is "minus" or "negative") text.Append('-');
            else if (w is "point" or "dot") text.Append('.');
            else if (Digits.TryGetValue(w, out var d)) text.Append(d);
            else if (w.All(char.IsDigit)) text.Append(w);
            else return null;
        }
        return decimal.TryParse(text.ToString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value : null;
    }

    /// <summary>"12.1 12.3" → 12.1, 12.3: only numbers written in digits, separated by spaces.</summary>
    private static IReadOnlyList<decimal>? SpacedNumbers(string part)
    {
        var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2) return null;
        var values = new List<decimal>();
        foreach (var t in tokens)
        {
            if (!decimal.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return null;
            values.Add(v);
        }
        return values;
    }
}
