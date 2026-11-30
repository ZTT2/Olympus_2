using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// A key that an earlier field list used and that formulas may still read as <c>{unit.&lt;key&gt;}</c>. Its value is
/// derived from the fields that replaced it, or else read from the value still stored under the old key.
/// </summary>
public sealed record RetiredReferenceKey(string Key, string Label, ReferenceFieldKind Kind, Func<ReferenceModel, string?> Derive);

/// <summary>What opening an older model in the editor fills in: new field values and the old keys they replace.</summary>
public sealed record ReferenceModelUpgrade(IReadOnlyDictionary<string, string> Values, IReadOnlySet<string> Replaced);

public static partial class ReferenceModelSchema
{
    /// <summary>
    /// The old keys still readable for a model of the group and unit type (architecture.md D116): never a key the
    /// current list already has.
    /// </summary>
    public static IReadOnlyList<RetiredReferenceKey> RetiredKeysFor(string? group, string? unitType = null)
    {
        var current = FieldsFor(group, unitType).Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var type = Modalities.Normalize(unitType);
        IEnumerable<RetiredReferenceKey> keys = group switch
        {
            _ when Is(group, ModalityGroup.XRay) => new[]
            {
                new RetiredReferenceKey("dapMeter", "DAP meter fitted", ReferenceFieldKind.YesNo, m => KapToYesNo(m["kapMeter"]) ?? m["dapMeter"]),
                FocalSpots, new RetiredReferenceKey("inherentFiltration", "Inherent filtration", ReferenceFieldKind.Number,
                    m => m["totalFiltration"] ?? m["inherentFiltration"]),
                Stored("detectorSize", "Detector size"), Stored("pixelPitch", "Pixel pitch", ReferenceFieldKind.Number)
            },
            _ when Is(group, ModalityGroup.Fluoroscopy) => new[]
            {
                FocalSpots, Stored("maxAkrNormal", "Max air kerma rate, normal mode", ReferenceFieldKind.Number),
                Stored("maxAkrHigh", "Max air kerma rate, high-level mode", ReferenceFieldKind.Number)
            },
            _ when Is(group, ModalityGroup.CT) => new[]
            {
                new RetiredReferenceKey("maxKvp", "Max tube potential", ReferenceFieldKind.Number,
                    m => NumbersOf(m["kvSettings"]) is { Count: > 0 } kv ? Format(kv.Max()) : m["maxKvp"]),
                Stored("smallBodyPhantom", "Displayed CTDIvol phantom for small/paediatric body")
            },
            _ when Is(group, ModalityGroup.Ultrasound) => new[] { Stored("maxFrequency", "Max transducer frequency", ReferenceFieldKind.Number) },
            _ when Is(group, ModalityGroup.Mammography) && !Is(type, Modalities.MammoMonitor) => new[]
            {
                FocalSpots, Mode("tomosynthesis", "Tomosynthesis", "DBT"), Mode("contrastEnhanced", "Contrast-enhanced", "Contrast-enhanced"),
                Stored("monitorResolution", "Diagnostic monitor resolution")
            },
            _ when Is(group, ModalityGroup.NuclearMedicine) && !Is(type, Modalities.NMPET) => new[]
            {
                new RetiredReferenceKey("hybridCt", "CT attached", ReferenceFieldKind.YesNo, m => m["ctOption"] switch
                {
                    null => m["hybridCt"],
                    "None" => "No",
                    _ => "Yes"
                }),
                Stored("tof", "Time of flight (PET)", ReferenceFieldKind.YesNo), Stored("axialFov", "Axial field of view (PET)", ReferenceFieldKind.Number)
            },
            _ => Array.Empty<RetiredReferenceKey>()
        };
        return keys.Where(k => !current.Contains(k.Key)).ToArray();
    }

    /// <summary>
    /// The new field values an older model's stored values give (only for fields still empty), and the old keys they
    /// replace, which the editor drops on save. Pure: the model is not changed.
    /// </summary>
    public static ReferenceModelUpgrade Upgrade(ReferenceModel model)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fields = FieldsFor(model.Modality, model.UnitType).ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);

        void Set(string key, string? value, string? oldKey = null)
        {
            if (!fields.ContainsKey(key) || string.IsNullOrWhiteSpace(value)) return;
            if (string.IsNullOrWhiteSpace(model[key])) values[key] = value.Trim();
            if (oldKey is not null) replaced.Add(oldKey);
        }

        if (model["dapMeter"] is { } dap)
            Set("kapMeter", dap.Trim().ToLowerInvariant() switch { "yes" => "Built-in chamber", "no" => "None", _ => null }, "dapMeter");
        // kapMeter was Yes/No on fluoroscopy before it became a choice.
        if (model["kapMeter"]?.Trim().ToLowerInvariant() is "yes" or "no" && fields.TryGetValue("kapMeter", out var kap) && kap.Kind == ReferenceFieldKind.Choice)
            values["kapMeter"] = IsYes(model["kapMeter"]) ? "Built-in chamber" : "None";
        if (model["inherentFiltration"] is { } inherent) Set("totalFiltration", inherent, "inherentFiltration");
        // "0,6 / 1,2" would read as small 0 and large 6: text with a decimal comma is left as it is (WP-07).
        if (!NumberText.IsAmbiguousFocalSpots(model["focalSpots"]) &&
            NumbersOf(model["focalSpots"]?.Replace('/', ';')) is { Count: >= 1 } spots && fields.ContainsKey("focalSpotSmall"))
        {
            Set("focalSpotSmall", Format(spots.Min()));
            Set("focalSpotLarge", Format(spots.Max()), "focalSpots");
        }

        var modes = new List<string>();
        if (IsYes(model["tomosynthesis"])) modes.AddRange(new[] { "2D", "DBT" });
        if (IsYes(model["contrastEnhanced"])) modes.Add("Contrast-enhanced");
        if (modes.Count > 0)
        {
            Set("fdaModes", JoinList(modes));
            if (fields.ContainsKey("fdaModes")) replaced.UnionWith(new[] { "tomosynthesis", "contrastEnhanced" });
        }

        if (string.Equals(model["generatorType"], "Battery / capacitor", StringComparison.OrdinalIgnoreCase))
        {
            Set("powerSource", "Battery");
            replaced.Add("generatorType"); // the old choice is not a waveform: the field is left for the user to choose
        }

        if (string.Equals(model["hybridCt"], "No", StringComparison.OrdinalIgnoreCase)) Set("ctOption", "None", "hybridCt");
        if (model["crystal"] is { } crystal && fields.ContainsKey("scintillator") &&
            fields["scintillator"].Options.Contains(crystal.Trim()))
            Set("scintillator", crystal, "crystal");

        // Lists typed before the list kind ("70 / 80 / 100", "W/Rh, W/Ag") become ";"-separated. A number list that may
        // hold a decimal comma ("7,5", "70 / 7,5", "0,6 / 1,2") is left as it is: it may be one number (WP-07).
        foreach (var field in fields.Values.Where(f => f.Kind == ReferenceFieldKind.List))
        {
            var text = model[field.Key];
            if (text is null || text.Contains(';')) continue;
            if (field.NumericItems && NumberText.IsAmbiguousStoredList(text)) continue;
            var items = field.NumericItems ? text.Split(new[] { '/', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (items.Length > 1) values[field.Key] = JoinList(items)!;
        }

        return new ReferenceModelUpgrade(values, replaced);
    }

    private static readonly RetiredReferenceKey FocalSpots = new("focalSpots", "Focal spots", ReferenceFieldKind.Text, m =>
        m["focalSpotSmall"] is { } small && m["focalSpotLarge"] is { } large ? $"{small.Trim()} / {large.Trim()}" : m["focalSpots"]);

    private static RetiredReferenceKey Stored(string key, string label, ReferenceFieldKind kind = ReferenceFieldKind.Text) =>
        new(key, label, kind, m => m[key]);

    /// <summary>Yes when the FDA-approved/cleared modes list <paramref name="mode"/>, No when the list is filled without it.</summary>
    private static RetiredReferenceKey Mode(string key, string label, string mode) => new(key, label, ReferenceFieldKind.YesNo, m =>
        SplitList(m["fdaModes"]) is { Count: > 0 } modes
            ? modes.Contains(mode, StringComparer.OrdinalIgnoreCase) ? "Yes" : "No"
            : m[key]);

    private static string? KapToYesNo(string? kap) => kap?.Trim() switch
    {
        "Built-in chamber" or "Calculated" => "Yes",
        "None" => "No",
        _ => null
    };

    private static bool IsYes(string? text) => string.Equals(text?.Trim(), "Yes", StringComparison.OrdinalIgnoreCase);

    private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
