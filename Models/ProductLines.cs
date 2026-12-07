using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models;

/// <summary>
/// The product line of a reference model: the manufacturer's series name that look-alike models share ("Revolution" for
/// "Revolution Apex" and "Revolution CT", "SOMATOM" for "SOMATOM Force", "LightSpeed" for "LightSpeed16"). Worked out from
/// the model name for the Library's tree and filters; never stored. The manufacturer is the make's brand (<see cref="MakeNames"/>).
/// </summary>
public static partial class ProductLines
{
    /// <summary>Lines named by two words, kept apart from the line of their first word ("Aquilion ONE" is not "Aquilion").</summary>
    private static readonly string[] TwoWordLines =
    {
        "Aquilion ONE", "Selenia Dimensions", "Spectral CT", "Allura Xper", "Innova IGS", "Ingenia Ambition", "Ingenia Elition"
    };

    /// <summary>The label of a reference model without a make.</summary>
    public const string NoManufacturer = "No manufacturer";

    /// <summary>A first word of letters then a number ("LightSpeed16", "MX4000", "HS70A"): the letters are the line.</summary>
    [GeneratedRegex(@"^(?<line>[A-Za-z]+)\d+[A-Za-z]*\+?$")]
    private static partial Regex LettersThenNumber();

    /// <summary>The manufacturer a make is shown under: its brand ("GE HealthCare" → "GE"), or "No manufacturer".</summary>
    public static string Manufacturer(string? make) => MakeNames.Brand(make) is { Length: > 0 } brand ? brand : NoManufacturer;

    /// <summary>
    /// The product line of a model: a known two-word line, else the first word of the model name (without the make's own
    /// first word, as in "Ziehm Solo"), cut at a hyphen ("DRX-Ascend" → "DRX") and without a number written onto it
    /// ("LightSpeed16" → "LightSpeed"). Empty when the model has no name.
    /// </summary>
    public static string Of(string? make, string? model)
    {
        var words = (model ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var makeWord = (make ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (words.Count > 1 && makeWord is not null && string.Equals(words[0], makeWord, StringComparison.OrdinalIgnoreCase))
            words.RemoveAt(0);
        if (words.Count == 0) return string.Empty;

        var name = string.Join(' ', words);
        foreach (var line in TwoWordLines)
            if (name.Equals(line, StringComparison.OrdinalIgnoreCase) || name.StartsWith(line + " ", StringComparison.OrdinalIgnoreCase))
                return line;

        var first = words[0];
        var hyphen = first.IndexOf('-');
        if (hyphen >= 2) first = first[..hyphen];
        if (LettersThenNumber().Match(first) is { Success: true } m) first = m.Groups["line"].Value;
        return first.TrimEnd('+');
    }

    /// <summary>
    /// The model name to show under its line's heading: without the line's words when something is left ("Revolution Apex"
    /// under Revolution → "Apex"), else the whole name. The make's first word is dropped too ("Ziehm Solo FD" → "Solo FD").
    /// </summary>
    public static string ShortName(string? make, string? model, string line)
    {
        var name = WithoutMake(make, model);
        if (line.Length > 0 && name.Length > line.Length + 1 && name.StartsWith(line + " ", StringComparison.OrdinalIgnoreCase))
            return name[(line.Length + 1)..].Trim();
        return name;
    }

    /// <summary>The model name without a leading copy of the make's first word ("Orthoscan TAU 1512" → "TAU 1512").</summary>
    public static string WithoutMake(string? make, string? model)
    {
        var name = (model ?? string.Empty).Trim();
        var makeWord = (make ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (makeWord is not null && name.Length > makeWord.Length + 1 && name.StartsWith(makeWord + " ", StringComparison.OrdinalIgnoreCase))
            return name[(makeWord.Length + 1)..].Trim();
        return name;
    }

    /// <summary>
    /// The spelling to show for a line that models write in several cases ("ARTIS" and "Artis"): the most used one, ties to
    /// the first in ordinal order.
    /// </summary>
    public static string Spelling(IEnumerable<string> spellings) =>
        spellings.GroupBy(s => s, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key).FirstOrDefault() ?? string.Empty;
}
