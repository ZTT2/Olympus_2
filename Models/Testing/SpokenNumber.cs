using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Reads one number out of what speech recognition heard for a reading (voice entry in the testing dialog): digits
/// ("12.4", "-3", "1,250") or words ("one point two five", "minus three", "twenty-five", "one hundred and five",
/// "point five", "zero point oh five"), or a mix ("12 point 4"). Words before the number are skipped and words after it
/// (a unit) are ignored; a second number makes it ambiguous, so the result is null. Pure.
/// </summary>
public static class SpokenNumber
{
    private static readonly Dictionary<string, int> Units = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["nought"] = 0, ["naught"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12,
        ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18,
        ["nineteen"] = 19,
    };

    private static readonly Dictionary<string, int> Tens = new(StringComparer.Ordinal)
    {
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fourty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70,
        ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly Dictionary<string, long> Scales = new(StringComparer.Ordinal)
    {
        ["thousand"] = 1_000, ["million"] = 1_000_000,
    };

    private static readonly HashSet<string> Signs = new(StringComparer.Ordinal) { "minus", "negative", "-", "−" };

    /// <summary>The number in <paramref name="heard"/>, or null when there is none or more than one.</summary>
    public static decimal? Parse(string? heard)
    {
        var tokens = Tokens(heard);
        var i = tokens.FindIndex(t => IsNumberStart(t) || Signs.Contains(t) || t == "point");
        if (i < 0) return null;

        var negative = false;
        if (Signs.Contains(tokens[i]))
        {
            negative = true;
            i++;
            if (i >= tokens.Count || !(IsNumberStart(tokens[i]) || tokens[i] == "point")) return null;
        }

        // "point five" has no whole part.
        decimal whole = 0;
        decimal? digitsWithPoint = null;
        if (tokens[i] != "point" && !TryWhole(tokens, ref i, out whole, out digitsWithPoint)) return null;
        var value = digitsWithPoint ?? whole;
        if (digitsWithPoint is null && i < tokens.Count && tokens[i] is "point" or "dot")
        {
            i++;
            var fraction = Fraction(tokens, ref i);
            if (fraction.Length == 0) return null;
            value = decimal.Parse(whole.ToString(CultureInfo.InvariantCulture) + "." + fraction, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }

        // Anything after the number is a unit or a word; another number makes it ambiguous.
        for (var k = i; k < tokens.Count; k++)
            if (IsNumberStart(tokens[k]) || tokens[k] == "point") return null;
        return negative ? -value : value;
    }

    private static List<string> Tokens(string? heard)
    {
        var text = new StringBuilder();
        foreach (var c in (heard ?? string.Empty).ToLowerInvariant())
            text.Append(c switch
            {
                '−' or '–' => '-',
                '"' or '\'' or '!' or '?' or ';' or ':' or '(' or ')' => ' ',
                _ => c,
            });
        var tokens = new List<string>();
        foreach (var raw in text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw.TrimEnd('.', ',');
            if (t.Length == 0) continue;
            // "1,250" is a thousands separator; "-3" is a sign and a number; "twenty-five" is two words.
            if (t.Any(char.IsDigit))
            {
                t = t.Replace(",", string.Empty, StringComparison.Ordinal);
                if (t.Length > 1 && t[0] == '-')
                {
                    tokens.Add("-");
                    t = t[1..];
                }
                tokens.Add(t);
                continue;
            }
            foreach (var part in t.Split('-', StringSplitOptions.RemoveEmptyEntries)) tokens.Add(part.Trim(','));
            if (t == "-") tokens.Add("-");
        }
        // "a hundred", "a thousand"
        for (var k = 0; k + 1 < tokens.Count; k++)
            if (tokens[k] == "a" && (tokens[k + 1] == "hundred" || Scales.ContainsKey(tokens[k + 1]))) tokens[k] = "one";
        return tokens;
    }

    private static bool IsDigits(string t) =>
        t.Length > 0 && decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) && t.Any(char.IsDigit);

    private static bool IsNumberStart(string t) => IsDigits(t) || Units.ContainsKey(t) || Tens.ContainsKey(t) || t == "hundred";

    /// <summary>
    /// The whole part: number words with hundred, thousand and million, or one run of digits. A run of digits with a decimal
    /// point is the whole number (<paramref name="complete"/>).
    /// </summary>
    private static bool TryWhole(List<string> tokens, ref int i, out decimal whole, out decimal? complete)
    {
        whole = 0;
        complete = null;
        if (IsDigits(tokens[i]))
        {
            var number = decimal.Parse(tokens[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            i++;
            if (tokens[i - 1].Contains('.', StringComparison.Ordinal))
            {
                complete = number;
                return true;
            }
            whole = number;
            // "2 thousand"
            if (i < tokens.Count && Scales.TryGetValue(tokens[i], out var s))
            {
                whole *= s;
                i++;
            }
            return true;
        }

        long total = 0, current = 0;
        var any = false;
        while (i < tokens.Count)
        {
            var t = tokens[i];
            if (Units.TryGetValue(t, out var u))
            {
                // "one two" is not one number: a unit word follows only nothing, a hundred or a tens word ("twenty five").
                var last = current % 100;
                if (last != 0 && (u >= 10 || last < 20 || last % 10 != 0)) break;
                current += u;
            }
            else if (Tens.TryGetValue(t, out var ten))
            {
                if (any && current % 100 != 0) break;
                current += ten;
            }
            else if (t == "hundred")
            {
                current = (current == 0 ? 1 : current) * 100;
            }
            else if (Scales.TryGetValue(t, out var scale))
            {
                total += (current == 0 ? 1 : current) * scale;
                current = 0;
            }
            else if (t == "and" && any && i + 1 < tokens.Count && (Units.ContainsKey(tokens[i + 1]) || Tens.ContainsKey(tokens[i + 1])))
            {
                i++;
                continue;
            }
            else
            {
                break;
            }
            any = true;
            i++;
        }
        whole = total + current;
        return any;
    }

    /// <summary>The digits after "point": one per digit word ("two five" → 25), a teen or tens word as its two digits, or digits.</summary>
    private static string Fraction(List<string> tokens, ref int i)
    {
        var digits = new StringBuilder();
        while (i < tokens.Count)
        {
            var t = tokens[i];
            if (t is "oh" or "o") digits.Append('0');
            else if (Units.TryGetValue(t, out var u)) digits.Append(u.ToString(CultureInfo.InvariantCulture));
            else if (Tens.TryGetValue(t, out var ten))
            {
                if (i + 1 < tokens.Count && Units.TryGetValue(tokens[i + 1], out var unit) && unit is > 0 and < 10)
                {
                    digits.Append((ten + unit).ToString(CultureInfo.InvariantCulture));
                    i++;
                }
                else digits.Append(ten.ToString(CultureInfo.InvariantCulture));
            }
            else if (t.All(char.IsDigit)) digits.Append(t);
            else break;
            i++;
        }
        return digits.ToString();
    }
}
