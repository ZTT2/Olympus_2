using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// Turns what speech recognition heard into order-bar text (D158): "Ketamine 1.5 milligrams per kilo." becomes
/// "ketamine 1.5 mg/kg", "blood pressure 90 over 50 over 2 minutes" becomes "bp 90/50 over 2 min", and spoken numbers
/// become digits ("twenty-five micrograms" is "25 mcg", "zero point five" is "0.5"). Pure.
/// </summary>
public static partial class VoiceOrderText
{
    public static string Clean(string? heard)
    {
        var t = Bracketed().Replace(heard ?? string.Empty, " ").ToLowerInvariant();
        t = t.Replace("'", "", StringComparison.Ordinal).Replace("\u2019", "", StringComparison.Ordinal);
        t = Punctuation().Replace(t, " ");
        t = Spaces().Replace(t, " ").Trim();
        t = Numbers(t);
        foreach (var (pattern, replacement) in Rules) t = Regex.Replace(t, pattern, replacement);
        return Spaces().Replace(t, " ").Trim();
    }

    /// <summary>
    /// Units are read in two passes: first every way a unit is said becomes its symbol ("mig", "em gee", "milligrams"
    /// are mg; "mikes", "mics" mcg; "kig", "kay gee", "kilo" kg; "mils", "cc" ml), then the symbols join up ("mg per
    /// kg" mg/kg, "mcg per kg per min" mcg/kg/min, "ml an hour" ml/h).
    /// </summary>
    private static readonly (string Pattern, string Replacement)[] Rules =
    [
        (@"\bblood pressure\b", "bp"),
        (@"\bheart rate\b", "hr"),
        (@"\brespiratory rate\b", "rr"),
        (@"\bsats\b|\bsaturations?\b|\bsp ?o2\b", "spo2"),
        (@"\bbp (\d+) (?:over|/) ?(\d+)\b", "bp $1/$2"),

        (@"\bmicro ?grams?\b|\bmcgs?\b|(?<=\d )(?:mics?|mikes?|em see gee|ugs?)\b", "mcg"),
        (@"\bmilligrams?\b|\bmgs?\b|(?<=\d )(?:migs?|em gees?|emgees?)\b", "mg"),
        (@"\bmillilit(?:re|er)s?\b|\bmls?\b|\bccs?\b|(?<=\d )(?:mils?|mills|cee cees?)\b", "ml"),
        (@"\bkilo(?:gram)?s?\b|\bkgs?\b|\bkigs?\b|\bkay gees?\b", "kg"),
        (@"\bgrams?\b|(?<=\d )gees?\b", "g"),
        (@"\bminutes?\b|\bmins?\b", "min"),
        (@"\bhours?\b|\bhrs\b", "h"),
        (@"\bseconds?\b|\bsecs?\b", "s"),

        (@"\b(mcg|mg|ml|g) (?:per|a|an|/) ?kg (?:per|a|an|every|/) ?(min|h)\b", "$1/kg/$2"),
        (@"\b(mcg|mg|ml|g) (?:per|a|an|/) ?kg\b", "$1/kg"),
        (@"\b(mcg|mg|ml|g) (?:per|a|an|every|/) ?(min|h)\b", "$1/$2"),
        (@"\b(?:per|a) kg\b", "/kg"),
        (@"(\d) (mg|mcg|g|ml)/", "$1 $2/"),
        (@" /kg\b", "/kg"),
    ];

    private static readonly Dictionary<string, int> Small = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7,
        ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14,
        ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20,
        ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    /// <summary>
    /// Runs of number words to digits: "five hundred" 500, "one point five" 1.5, "point four" 0.4, "twenty-five" 25, and
    /// the way pressures and rates are said, "one twenty over eighty" 120 80, "one forty five" 145.
    /// </summary>
    private static string Numbers(string t)
    {
        var words = t.Split(' ').SelectMany(w => w.Contains('-') && w.Split('-').All(IsNumberWord) ? w.Split('-') : [w]).ToList();
        var output = new List<string>();
        for (var i = 0; i < words.Count;)
        {
            var startsDecimal = words[i] == "point" && i + 1 < words.Count && IsDigitWord(words[i + 1]);
            if (!Small.ContainsKey(words[i]) && !startsDecimal)
            {
                output.Add(words[i++]);
                continue;
            }
            long whole = 0, group = 0;
            var decimals = new StringBuilder();
            var any = false;
            while (i < words.Count)
            {
                var w = words[i];
                if (Small.TryGetValue(w, out var v))
                {
                    if (!any || group == 0) group = v;
                    else if (group % 100 >= 20 && group % 10 == 0 && v < 10) group += v;
                    else if (group >= 100 && group % 100 == 0 && v < 100) group += v;
                    else if (group is > 0 and < 10 && whole == 0 && v >= 10) group = group * 100 + v;
                    else break;
                }
                else if (w == "hundred" && any && group is > 0 and < 10) group *= 100;
                else if (w == "thousand" && any && group > 0)
                {
                    whole += group * 1000;
                    group = 0;
                }
                else if (w == "point" && i + 1 < words.Count && IsDigitWord(words[i + 1]))
                {
                    i++;
                    while (i < words.Count && IsDigitWord(words[i])) decimals.Append(Small[words[i++]]);
                    break;
                }
                else break;
                any = true;
                i++;
            }
            var number = (whole + group).ToString(CultureInfo.InvariantCulture);
            output.Add(decimals.Length > 0 ? number + "." + decimals : number);
        }
        return string.Join(' ', output);
    }

    private static bool IsDigitWord(string w) => Small.TryGetValue(w, out var v) && v < 10;

    private static bool IsNumberWord(string w) => Small.ContainsKey(w) || w is "hundred" or "thousand" or "point";

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"[,!?;:""]|\.(?!\d)")]
    private static partial Regex Punctuation();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
