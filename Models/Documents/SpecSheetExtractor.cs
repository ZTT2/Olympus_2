using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Documents;

/// <summary>
/// A value proposed for a reference model field from a spec sheet (RES.06): the field, the value, the page it was read on and the line
/// it came from, and whether the rules or the Claude API read it. Shown for Accept or Skip; nothing is saved until accepted.
/// </summary>
public sealed record SpecProposal(string Key, string Label, string Value, int? Page, string? Evidence, string Reader)
{
    public const string RulesReader = "Rules";
    public const string ClaudeReader = "Claude";
    public string PageText => Page is { } p ? $"p. {p.ToString(CultureInfo.InvariantCulture)}" : "";
}

/// <summary>
/// The rule-based spec-sheet reader (RES.06), always available: for each of the model's fields it looks for "Label: value" (or
/// "Label value") on each page, using the field's label and a few common spec-sheet words, and proposes the first value found with
/// its page. Numbers keep their range ("40 - 150"); a choice field only takes one of its choices. Pure: the caller reads the pages.
/// </summary>
public static class SpecSheetExtractor
{
    /// <summary>Extra words spec sheets use for a field, by key (the field's own label is always tried first).</summary>
    private static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["maxKvp"] = ["max kV", "maximum kV", "kV range", "tube voltage", "kVp"],
        ["minKvp"] = ["min kV", "minimum kV"],
        ["maxMa"] = ["max mA", "maximum mA", "tube current", "mA range"],
        ["minExposureTime"] = ["shortest exposure time", "min exposure time", "minimum exposure time"],
        ["focalSpotSmall"] = ["small focal spot", "focal spot small", "focal spot (small)"],
        ["focalSpotLarge"] = ["large focal spot", "focal spot large", "focal spot (large)"],
        ["detectorType"] = ["detector type", "detector technology"],
        ["pixelPitch"] = ["pixel pitch", "pixel size"],
        ["detectorSize"] = ["detector size", "active area", "image area"],
        ["detectorRows"] = ["detector rows", "number of rows", "slices"],
        ["coverage"] = ["z-axis coverage", "detector coverage", "coverage"],
        ["bore"] = ["gantry aperture", "bore diameter", "bore", "aperture"],
        ["scanFov"] = ["scan field of view", "sfov", "field of view"],
        ["fieldStrength"] = ["field strength", "magnet strength"],
        ["sid"] = ["source to image distance", "sid"],
        ["maxCompression"] = ["max compression force", "compression force"],
        ["maxLuminance"] = ["maximum luminance", "max luminance", "luminance"],
        ["heads"] = ["number of heads", "detector heads"],
        ["crystal"] = ["crystal", "scintillator"],
        ["intrinsicResolution"] = ["intrinsic spatial resolution", "intrinsic resolution"],
        ["energyResolution"] = ["energy resolution"],
        ["generatorType"] = ["generator type", "generator"],
        ["pulseRates"] = ["pulse rates", "pulsed fluoroscopy"],
    };

    private static readonly Regex Number = new(@"\d+(?:[.,]\d+)?(?:\s*(?:-|–|to)\s*\d+(?:[.,]\d+)?)?", RegexOptions.CultureInvariant);

    /// <summary>One proposal per field that the pages name, in the fields' order. Fields with a value in <paramref name="filled"/> are skipped.</summary>
    public static List<SpecProposal> Extract(IReadOnlyList<string> pageTexts, IEnumerable<ReferenceField> fields,
        IReadOnlyDictionary<string, string?>? filled = null)
    {
        var lines = pageTexts.SelectMany((text, i) => (text ?? string.Empty).Split('\n')
                .Select(l => (Page: i + 1, Line: Regex.Replace(l, @"\s+", " ").Trim())))
            .Where(x => x.Line.Length > 0)
            .ToList();
        var proposals = new List<SpecProposal>();
        foreach (var field in fields)
        {
            if (field.Kind == ReferenceFieldKind.Link || !string.IsNullOrWhiteSpace(filled?.GetValueOrDefault(field.Key))) continue;
            if (FindValue(lines, field) is { } found)
                proposals.Add(new SpecProposal(field.Key, field.Label, found.Value, found.Page, found.Line, SpecProposal.RulesReader));
        }
        return proposals;
    }

    private static (string Value, int Page, string Line)? FindValue(List<(int Page, string Line)> lines, ReferenceField field)
    {
        var labels = new[] { field.Label }.Concat(Synonyms.GetValueOrDefault(field.Key) ?? []).Where(l => l.Trim().Length >= 3).ToList();
        foreach (var label in labels)
        {
            var pattern = new Regex($@"(?:^|\W){Regex.Escape(label.Trim())}\s*(?:\([^)]*\))?\s*[:=]?\s*(?<rest>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            foreach (var (page, line) in lines)
            {
                var match = pattern.Match(line);
                if (!match.Success) continue;
                if (ValueFor(field, match.Groups["rest"].Value) is { } value) return (value, page, line);
            }
        }
        return null;
    }

    /// <summary>The value a field takes from the text after its label, or null when the text does not fit the field.</summary>
    internal static string? ValueFor(ReferenceField field, string rest)
    {
        rest = rest.Trim().TrimStart(':', '=', '-', '–').Trim();
        if (rest.Length == 0) return null;
        switch (field.Kind)
        {
            case ReferenceFieldKind.Number:
                var number = Number.Match(rest);
                return number.Success ? Regex.Replace(number.Value, @"\s*(?:–|to)\s*", " - ").Replace(',', '.') : null;
            case ReferenceFieldKind.YesNo:
                return Regex.IsMatch(rest, @"^(yes|standard|included)\b", RegexOptions.IgnoreCase) ? "Yes"
                    : Regex.IsMatch(rest, @"^(no|none|not available)\b", RegexOptions.IgnoreCase) ? "No" : null;
            case ReferenceFieldKind.Choice:
                return field.Choices?.FirstOrDefault(c => Regex.IsMatch(rest, $@"(?:^|\W){Regex.Escape(c)}(?:$|\W)", RegexOptions.IgnoreCase));
            default:
                var text = rest.Length > 80 ? rest[..80].TrimEnd() : rest;
                return text.Length == 0 ? null : text;
        }
    }
}
