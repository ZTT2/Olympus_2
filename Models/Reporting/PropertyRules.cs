using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Reporting;

/// <summary>
/// The one set of value rules for a test report template's block properties and its page and style settings (A06-03):
/// the layout editor, the field forms of the properties pane and the template validator all check a value here, so they
/// accept the same values and say the same sentence. The layout JSON reader keeps its own, looser shape check on purpose:
/// it reads stored versions, and a rule it does not have must never make a published version unreadable.
/// </summary>
public static class PropertyRules
{
    /// <summary>The paper sizes a template may use (page setting <c>size</c>).</summary>
    public static readonly IReadOnlyList<string> PageSizes = new[] { "Letter", "A4" };

    /// <summary>The page orientations a template may use (page setting <c>orientation</c>).</summary>
    public static readonly IReadOnlyList<string> PageOrientations = new[] { "portrait", "landscape" };

    /// <summary>The smallest page margin in points.</summary>
    public const double MinMargins = 18;

    /// <summary>The largest page margin in points.</summary>
    public const double MaxMargins = 72;

    /// <summary>The smallest base text size in points.</summary>
    public const double MinBaseSize = 8;

    /// <summary>The largest base text size in points.</summary>
    public const double MaxBaseSize = 12;

    /// <summary>The page settings as properties, in the order the properties pane shows them.</summary>
    public static readonly IReadOnlyList<PropertyDescription> PageSettings = new PropertyDescription[]
    {
        new("size", "Paper size", PropertyKind.Choice, null, Choices: PageSizes),
        new("orientation", "Orientation", PropertyKind.Choice, null, Choices: PageOrientations),
        new("margins", "Margins (pt)", PropertyKind.Number, null, MinMargins, MaxMargins),
        new("font", "Font", PropertyKind.Text, null),
        new("baseSize", "Base size (pt)", PropertyKind.Number, null, MinBaseSize, MaxBaseSize),
        new("draftWatermark", "DRAFT watermark on unsigned reports", PropertyKind.Boolean, null),
        new("internalWatermark", "INTERNAL watermark on the internal copy", PropertyKind.Boolean, null),
        new("bookmarks", "PDF bookmarks from headings", PropertyKind.Boolean, null),
        new("archivePdf", "Archive-ready PDF (PDF/A)", PropertyKind.Boolean, null)
    };

    /// <summary>The style settings as properties, in the order the properties pane shows them.</summary>
    public static readonly IReadOnlyList<PropertyDescription> StyleSettings = new PropertyDescription[]
    {
        new("accent", "Accent color", PropertyKind.Text, null),
        new("tableStripe", "Stripe table rows", PropertyKind.Boolean, null),
        new("nearLimitPercent", "Near-limit band (% of the limit, 0 = off)", PropertyKind.Number, null, 0, ResultInsights.MaxNearLimitPercent)
    };

    /// <summary>Null when the value fits the property's kind, range and choices; otherwise the first problem as one readable sentence.</summary>
    public static string? Check(PropertyDescription p, JsonNode value) => Problems(p, value).FirstOrDefault();

    /// <summary>
    /// Every problem with the value, each one readable sentence naming the property by its label. Only an ordered choice list
    /// can have more than one (one per item that is not a choice).
    /// </summary>
    public static IEnumerable<string> Problems(PropertyDescription p, JsonNode value)
    {
        var label = p.Label;
        switch (p.Kind)
        {
            case PropertyKind.Text:
            case PropertyKind.TokenText:
            case PropertyKind.ImagePath:
                if (Text(value) is null) yield return $"{label} must be text.";
                break;
            case PropertyKind.Choice:
                if (Text(value) is not { } choice) yield return $"{label} must be one of the listed choices.";
                else if (p.Choices is not null && !p.Choices.Contains(choice, StringComparer.Ordinal))
                    yield return $"'{choice}' is not a choice for {label}.";
                break;
            case PropertyKind.Integer:
            case PropertyKind.Number:
                if (Number(value) is not { } n) yield return $"{label} must be a number.";
                else if (p.Kind == PropertyKind.Integer && n != Math.Floor(n)) yield return $"{label} must be a whole number.";
                else if (!InRange(p, n)) yield return $"{label} must be {RangeWords(p)}.";
                break;
            case PropertyKind.Boolean:
                if (Flag(value) is null) yield return $"{label} must be true or false.";
                break;
            case PropertyKind.Snippet:
                if (Text(value) is null) yield return $"{label} must be the name of a shared text.";
                break;
            case PropertyKind.TestId:
            case PropertyKind.Section:
                if (Text(value) is null && !AllText(value)) yield return $"{label} must be text or a list of text.";
                break;
            case PropertyKind.TextList:
            case PropertyKind.TokenTextList:
                if (!AllText(value)) yield return $"{label} must be a list of text.";
                break;
            case PropertyKind.OrderedChoices:
                if (!AllText(value)) yield return $"{label} must be a list of choices.";
                else if (p.Choices is not null)
                    foreach (var item in ((JsonArray)value).Select(Text))
                        if (!p.Choices.Contains(item!, StringComparer.Ordinal))
                            yield return $"'{item}' is not a choice for {label}.";
                break;
            case PropertyKind.Widths:
                if (value is not JsonArray widths || widths.Count is not (2 or 3) || widths.Any(w => Number(w) is not > 0))
                    yield return $"{label} must be 2 or 3 positive numbers.";
                break;
            case PropertyKind.InfoRows:
                if (value is not JsonArray rows) yield return $"{label} must be a list of rows.";
                else if (rows.Any(row => row is not JsonObject o || o.Any(kv => kv.Key is not ("label" or "value") || (kv.Value is not null && Text(kv.Value) is null))))
                    yield return $"Each row of {label} must have a label and a value, both text.";
                break;
        }
    }

    /// <summary>True when the number is within the property's lower and upper limits (either may be missing).</summary>
    public static bool InRange(PropertyDescription p, double n) => !(p.Min is { } min && n < min) && !(p.Max is { } max && n > max);

    /// <summary>The property's limits in words, such as "between 1 and 3", "at least 0" or "at most 36".</summary>
    public static string RangeWords(PropertyDescription p) => (p.Min, p.Max) switch
    {
        ({ } lo, { } hi) => $"between {Format(lo)} and {Format(hi)}",
        ({ } lo, null) => $"at least {Format(lo)}",
        (null, { } hi) => $"at most {Format(hi)}",
        _ => "in range"
    };

    /// <summary>A JSON string's text; null for anything else.</summary>
    public static string? Text(JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

    /// <summary>A JSON true or false; null for anything else.</summary>
    public static bool? Flag(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        return v.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }

    /// <summary>
    /// A finite JSON number; null for anything else (a numeric string is not a number here). Read from JSON text or set in
    /// memory by the designer (an int, a double), so each number type is tried in turn.
    /// </summary>
    public static double? Number(JsonNode? n)
    {
        if (n is not JsonValue v || v.GetValueKind() != JsonValueKind.Number) return null;
        double d;
        if (v.TryGetValue<double>(out var dbl)) d = dbl;
        else if (v.TryGetValue<int>(out var i)) d = i;
        else if (v.TryGetValue<long>(out var l)) d = l;
        else if (v.TryGetValue<decimal>(out var m)) d = (double)m;
        else if (v.TryGetValue<float>(out var f)) d = f;
        else if (!double.TryParse(v.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return null;
        return double.IsFinite(d) ? d : null;
    }

    /// <summary>True when the node is a list whose every item is a JSON string.</summary>
    public static bool AllText(JsonNode? n) => n is JsonArray a && a.All(x => Text(x) is not null);

    private static string Format(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
}
