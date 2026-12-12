using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Reporting;

/// <summary>The paper and font of a test report template (page, margins, font, base size).</summary>
public sealed class PageSettings
{
    /// <summary>The paper size name, "Letter" by default.</summary>
    public string Size { get; set; } = "Letter";

    /// <summary>"portrait" or "landscape".</summary>
    public string Orientation { get; set; } = "portrait";

    /// <summary>The page margin in points (43.2 is 0.6 inch).</summary>
    public double Margins { get; set; } = 43.2;

    /// <summary>The font family name for all text.</summary>
    public string Font { get; set; } = "Lato";

    /// <summary>The base text size in points.</summary>
    public double BaseSize { get; set; } = 9;

    /// <summary>A copy with another orientation (a run of turned pages, RPT.08).</summary>
    public PageSettings WithOrientation(string orientation)
    {
        var copy = (PageSettings)MemberwiseClone();
        copy.Orientation = orientation;
        return copy;
    }

    /// <summary>RPT.03: a diagonal DRAFT watermark on every page of a report whose test session is not signed.</summary>
    public bool DraftWatermark { get; set; }

    /// <summary>RPT.03: a diagonal INTERNAL watermark on every page of the internal copy (never on a client copy).</summary>
    public bool InternalWatermark { get; set; }

    /// <summary>RPT.17: make an archive-ready PDF (PDF/A-2b, fonts embedded, title, author and subject set).</summary>
    public bool ArchivePdf { get; set; }

    /// <summary>RPT.01: body headings become PDF bookmarks (the outline a PDF reader shows beside the pages).</summary>
    public bool Bookmarks { get; set; }

    /// <summary>The on/off page settings above by their JSON names, written only when on so older layouts keep their content hash.</summary>
    public static readonly IReadOnlyList<string> FlagNames = new[] { "draftWatermark", "internalWatermark", "archivePdf", "bookmarks" };

    /// <summary>The value of an on/off page setting by its JSON name; false for an unknown name.</summary>
    public bool Flag(string name) => name switch
    {
        "draftWatermark" => DraftWatermark,
        "internalWatermark" => InternalWatermark,
        "archivePdf" => ArchivePdf,
        "bookmarks" => Bookmarks,
        _ => false
    };

    /// <summary>Sets an on/off page setting by its JSON name; false for an unknown name.</summary>
    public bool SetFlag(string name, bool value)
    {
        switch (name)
        {
            case "draftWatermark": DraftWatermark = value; return true;
            case "internalWatermark": InternalWatermark = value; return true;
            case "archivePdf": ArchivePdf = value; return true;
            case "bookmarks": Bookmarks = value; return true;
            default: return false;
        }
    }
}

/// <summary>The colours and table style of a test report template.</summary>
public sealed class StyleSettings
{
    /// <summary>The accent colour as a hex string.</summary>
    public string Accent { get; set; } = "#1F4E79";

    /// <summary>True to shade every other table row.</summary>
    public bool TableStripe { get; set; } = true;

    /// <summary>
    /// RPT.12: the near-limit band in percent (0 = off): a passing result within this share of its limit prints an amber
    /// "Near limit" mark and counts as needing attention. Written to the layout JSON only when on.
    /// </summary>
    public double NearLimitPercent { get; set; }
}

/// <summary>The stored form of a test report template version: page, styles and the three lists of blocks.</summary>
public sealed class ReportLayout
{
    /// <summary>Paper and font settings.</summary>
    public PageSettings Page { get; set; } = new();

    /// <summary>Colours and table style.</summary>
    public StyleSettings Styles { get; set; } = new();

    /// <summary>The blocks repeated at the top of every page.</summary>
    public List<ReportBlock> Header { get; set; } = new();

    /// <summary>The blocks of the report itself.</summary>
    public List<ReportBlock> Body { get; set; } = new();

    /// <summary>The blocks repeated at the foot of every page.</summary>
    public List<ReportBlock> Footer { get; set; } = new();
}

/// <summary>One block of a test report template: a type, its properties, and optional condition and tags.</summary>
public sealed class ReportBlock
{
    /// <summary>The block type name from the block catalogue (for example "summaryTable").</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>The block's id, unique within the layout.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The block's properties; never null.</summary>
    public JsonObject Props { get; set; } = new();

    /// <summary>A condition on the test session (spec 3.3); null means always.</summary>
    public string? When { get; set; }

    /// <summary>Tags such as "internal" (left out of a client copy).</summary>
    public List<string> Tags { get; set; } = new();

    /// <summary>For a columns block: the blocks of each column; null for other blocks.</summary>
    public List<List<ReportBlock>>? Children { get; set; }

    /// <summary>True when the block carries the tag (case-insensitive).</summary>
    public bool HasTag(string tag) => Tags.Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));

    private JsonNode? Raw(string name)
    {
        if (Props.TryGetPropertyValue(name, out var node) && node is not null) return node;
        return BlockCatalogue.Find(Type)?.Properties.FirstOrDefault(p => p.Name == name)?.Default;
    }

    /// <summary>The text property, else the catalogue default, else null.</summary>
    public string? Str(string name)
    {
        if (Raw(name) is JsonValue v)
            return v.TryGetValue<string>(out var s) ? s : v.ToString();
        return null;
    }

    /// <summary>The number property, else the catalogue default, else null.</summary>
    public double? Num(string name) => Number(Raw(name));

    private static double? Number(JsonNode? node)
    {
        if (node is not JsonValue v) return null;
        if (v.TryGetValue<double>(out var d)) return d;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<decimal>(out var m)) return (double)m;
        if (v.TryGetValue<string>(out var s) &&
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p)) return p;
        return null;
    }

    /// <summary>The true/false property, else the catalogue default, else <paramref name="fallback"/>.</summary>
    public bool Flag(string name, bool fallback = false)
    {
        if (Raw(name) is JsonValue v && v.TryGetValue<bool>(out var b)) return b;
        return fallback;
    }

    /// <summary>The list of text values, else the catalogue default, else empty.</summary>
    public IReadOnlyList<string> Strings(string name)
    {
        if (Raw(name) is not JsonArray array) return Array.Empty<string>();
        return array.Where(n => n is JsonValue)
            .Select(n => n!.AsValue().TryGetValue<string>(out var s) ? s : n.ToString())
            .ToList();
    }

    /// <summary>The list of row objects, else the catalogue default, else empty.</summary>
    public IReadOnlyList<JsonObject> Rows(string name)
    {
        if (Raw(name) is not JsonArray array) return Array.Empty<JsonObject>();
        return array.OfType<JsonObject>().ToList();
    }

    /// <summary>The list of numbers, else the catalogue default, else empty.</summary>
    public IReadOnlyList<double> Numbers(string name)
    {
        if (Raw(name) is not JsonArray array) return Array.Empty<double>();
        return array.Select(Number).Where(d => d.HasValue).Select(d => d!.Value).ToList();
    }
}
