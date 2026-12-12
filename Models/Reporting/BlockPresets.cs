using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Reporting;

/// <summary>A ready-made block: a block type with some properties already set (for example an info panel of the site rows).</summary>
/// <param name="Key">Stable key, used in a drag payload as "preset:" plus the key.</param>
/// <param name="Label">Name shown in the palette.</param>
/// <param name="Type">The block type it makes.</param>
/// <param name="Props">Properties set after the block is inserted.</param>
public sealed record BlockPreset(string Key, string Label, string Type, IReadOnlyDictionary<string, JsonNode?> Props);

/// <summary>The palette's presets and the one entry point that inserts a palette entry (a block type or a preset) into a layout.</summary>
public static class BlockPresets
{
    /// <summary>Prefix of a preset in a drag payload or palette entry id.</summary>
    public const string PresetPrefix = "preset:";

    private static readonly IReadOnlyList<BlockPreset> Presets = Build();

    /// <summary>Every preset, in palette order.</summary>
    public static IReadOnlyList<BlockPreset> All => Presets;

    /// <summary>The preset with a key, or null.</summary>
    public static BlockPreset? Find(string key) =>
        Presets.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.Ordinal));

    /// <summary>
    /// The region a preset belongs in by its nature (the page header text goes in the header, the page number footer text in the footer),
    /// or null when it has no preferred region (it goes wherever the palette puts it, normally the body).
    /// </summary>
    public static string? PreferredRegion(string key) => key switch
    {
        "pageHeader" => BlockTarget.Header,
        "pageFooter" => BlockTarget.Footer,
        _ => null
    };

    /// <summary>
    /// Inserts a palette entry: <paramref name="payload"/> is a block type, or "preset:" plus a preset key (insert the type, then set the
    /// preset's properties). A refusal from <see cref="LayoutEditor"/> is returned as the problem and the layout is unchanged.
    /// </summary>
    public static LayoutEdit Insert(ReportLayout layout, string payload, BlockTarget target)
    {
        if (string.IsNullOrWhiteSpace(payload)) return new LayoutEdit(layout, "There is nothing to insert.");

        if (!payload.StartsWith(PresetPrefix, StringComparison.Ordinal))
        {
            var plain = LayoutEditor.Insert(layout, payload, target);
            return plain.Ok ? plain : new LayoutEdit(layout, plain.Problem);
        }

        var key = payload[PresetPrefix.Length..];
        if (Find(key) is not { } preset) return new LayoutEdit(layout, $"There is no preset '{key}'.");

        var inserted = LayoutEditor.Insert(layout, preset.Type, target);
        if (!inserted.Ok || inserted.BlockId is not { } id) return new LayoutEdit(layout, inserted.Problem ?? "The block could not be inserted.");

        var work = inserted.Layout;
        foreach (var (name, value) in preset.Props)
        {
            var set = LayoutEditor.SetProp(work, id, name, value?.DeepClone());
            if (!set.Ok) return new LayoutEdit(layout, set.Problem);
            work = set.Layout;
        }

        return new LayoutEdit(work, null, id);
    }

    // ---- the table ----

    private static IReadOnlyList<BlockPreset> Build() => new[]
    {
        Panel("infoSite", "Info panel — Site", "Site",
            ("Site", "{site.name}"), ("Facility", "{site.facility}"), ("Address", "{site.address}"),
            ("City", "{site.city}"), ("State", "{site.state}"), ("ZIP", "{site.zip}")),
        Panel("infoUnit", "Info panel — Unit", "Unit",
            ("Unit", "{unit.label}"), ("Make", "{unit.make}"), ("Model", "{unit.model}"), ("Serial number", "{unit.serial}"),
            ("Local ID", "{unit.localId}"), ("Room", "{unit.room}")),
        Panel("infoSession", "Info panel — Test session", "Test session",
            ("Test date", "{session.testDateLong}"), ("Test type", "{session.testType}"), ("Status", "{session.status}"),
            ("Overall result", "{session.overall}"), ("Version", "{session.version}")),
        Panel("infoPhysicist", "Info panel — Physicist", "Physicist",
            ("Physicist", "{session.physicist}"), ("Signed by", "{session.signedBy}"),
            ("Credentials", "{session.signedCredentials}"), ("Signed on", "{session.signedDate}")),
        Preset("pageHeader", "Page header text", "text", ("text", S("{site.name} - {unit.label}")), ("style", S("small"))),
        Preset("pageFooter", "Page number footer text", "text",
            ("text", S("Page {page.number} of {page.count}")), ("style", S("small")), ("align", S("center"))),
        Preset("failedOnly", "Failed tests only summary table", "summaryTable",
            ("title", S("Failed tests")), ("filter", S("failed")),
            ("columns", Strings("test", "section", "result", "limits", "status"))),
        Preset("readingsWork", "Readings with work shown", "readings",
            ("title", S("Readings with work shown")), ("showFormula", B(true)), ("showWork", B(true))),
        Preset("twoColumn", "Two-column row", "columns", ("widths", Numbers(1, 1))),
        Preset("resultBadgeCounts", "Result badge with counts", "resultBadge", ("showCounts", B(true))),
        Preset("signatureBlock", "Signature block", "signature",
            ("lines", Strings("Medical physicist[[: {session.physicist}]]", "Reviewed by", "Date")), ("showSigned", B(true))),

        // RPT.14: data chart presets by modality, with axes, limits and reference lines set; the series name the practice suites'
        // input pages (change them for another suite).
        Preset("chartCtLinearity", "Chart preset — CT number linearity", "dataChart",
            ("title", S("CT Number Linearity")), ("kind", S("scatter")), ("xLabel", S("Nominal CT number (HU)")), ("yLabel", S("Measured CT number (HU)")),
            ("series", Strings("Measured | 0 ; -95 ; 120 ; 955 ; -1000 | {data.phantom.ctNumbers.water.1} ; {data.phantom.ctNumbers.poly.1} ; " +
                               "{data.phantom.ctNumbers.acrylic.1} ; {data.phantom.ctNumbers.teflon.1} ; {data.phantom.ctNumbers.air.1} | points+fit")),
            ("height", N(180))),
        Preset("chartKvpAccuracy", "Chart preset — kVp accuracy", "dataChart",
            ("title", S("kVp Accuracy")), ("kind", S("scatter")), ("xLabel", S("kVp")), ("yLabel", S("% Error")), ("yMin", N(-10)), ("yMax", N(10)),
            ("series", Strings("% Error | {data.technique.shots.kvp.1} ; {data.technique.shots.kvp.2} ; {data.technique.shots.kvp.6} ; {data.technique.shots.kvp.7} | " +
                               "{data.technique.kvpErr60} ; {data.technique.kvpErr80} ; {data.technique.kvpErr100} ; {data.technique.kvpErr120} | points")),
            ("lines", Strings("+5 % limit | 5 | dashed", "-5 % limit | -5 | dashed"))),
        Preset("chartMrSnrCoils", "Chart preset — MR SNR over coils", "dataChart",
            ("title", S("SNR by Coil")), ("kind", S("bar")), ("yLabel", S("SNR")), ("grouped", B(true)),
            ("series", Strings("Measured SNR | | {data.coils.volume.snr}", "Baseline | | {data.coils.volume.baseline}"))),
        Preset("chartHvl", "Chart preset — HVL against kVp", "dataChart",
            ("title", S("HVL vs. kVp")), ("kind", S("line")), ("xLabel", S("kVp")), ("yLabel", S("HVL (mm Al)")),
            ("series", Strings("Measured HVL | {data.technique.shots.kvp.1} ; {data.technique.shots.kvp.2} ; {data.technique.shots.kvp.6} ; {data.technique.shots.kvp.7} | " +
                               "{data.technique.shots.hvl.1} ; {data.technique.shots.hvl.2} ; {data.technique.shots.hvl.6} ; {data.technique.shots.hvl.7} | dashed",
                               "Minimum allowed | {data.technique.shots.kvp.1} ; {data.technique.shots.kvp.2} ; {data.technique.shots.kvp.6} ; {data.technique.shots.kvp.7} | " +
                               "{data.technique.shots.hvlMin.1} ; {data.technique.shots.hvlMin.2} ; {data.technique.shots.hvlMin.6} ; {data.technique.shots.hvlMin.7} | dashed"))),
        Preset("chartHvlTrend", "Chart preset — HVL trend over visits", "chart",
            ("title", S("HVL Trend")), ("kind", S("history")), ("sessions", I(10)), ("height", N(160)))
    };

    private static JsonNode N(double value) => JsonValue.Create(value)!;

    private static JsonNode I(int value) => JsonValue.Create(value)!;

    private static BlockPreset Preset(string key, string label, string type, params (string Name, JsonNode? Value)[] props) =>
        new(key, label, type, props.ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal));

    private static BlockPreset Panel(string key, string label, string title, params (string Label, string Value)[] rows) =>
        Preset(key, label, "infoPanel", ("title", S(title)),
            ("rows", new JsonArray(rows.Select(r => (JsonNode?)new JsonObject { ["label"] = r.Label, ["value"] = r.Value }).ToArray())));

    private static JsonNode S(string value) => JsonValue.Create(value)!;

    private static JsonNode B(bool value) => JsonValue.Create(value)!;

    private static JsonNode Strings(params string[] values) =>
        new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    private static JsonNode Numbers(params double[] values) =>
        new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
}
