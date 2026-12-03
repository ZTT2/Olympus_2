using System.Text.RegularExpressions;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// Turns what speech recognition heard into order-bar text (D157): "Ketamine 1.5 milligrams per kilo." becomes
/// "ketamine 1.5 mg/kg", "blood pressure 90 over 50 over 2 minutes" becomes "bp 90/50 over 2 min". Pure.
/// </summary>
public static partial class VoiceOrderText
{
    public static string Clean(string? heard)
    {
        var t = Bracketed().Replace(heard ?? string.Empty, " ").ToLowerInvariant();
        t = Punctuation().Replace(t, " ");
        t = Spaces().Replace(t, " ").Trim();
        foreach (var (pattern, replacement) in Rules) t = Regex.Replace(t, pattern, replacement);
        return Spaces().Replace(t, " ").Trim();
    }

    private static readonly (string Pattern, string Replacement)[] Rules =
    [
        (@"\bblood pressure\b", "bp"),
        (@"\bheart rate\b", "hr"),
        (@"\brespiratory rate\b", "rr"),
        (@"\bsats\b|\bsaturations?\b|\bsp ?o2\b", "spo2"),
        (@"\bbp (\d+) (?:over|/) ?(\d+)\b", "bp $1/$2"),
        (@"\bmicrograms? per (?:kilo(?:gram)?s?|kg) per minute\b", "mcg/kg/min"),
        (@"\bmilligrams? per (?:kilo(?:gram)?s?|kg)\b", "mg/kg"),
        (@"\bmicrograms?\b|\bmcgs?\b|\bmics\b", "mcg"),
        (@"\bmilligrams?\b|\bmgs\b", "mg"),
        (@"\bgrams?\b", "g"),
        (@"\bmillilit(?:re|er)s?\b|\bmls\b", "ml"),
        (@"\bmls? per hour\b", "ml/h"),
        (@"\bper kilo(?:gram)?s?\b", "/kg"),
        (@"\bminutes?\b|\bmins\b", "min"),
        (@"\bseconds?\b|\bsecs?\b", "s"),
        (@"(\d) (mg|mcg|g|ml)/", "$1 $2/"),
        (@" /kg\b", "/kg"),
    ];

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"[,!?;:""]|\.(?!\d)")]
    private static partial Regex Punctuation();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
