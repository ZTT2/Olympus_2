using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Details tab's iterative lines (plan step 8.7, addendum §3 Details) from a reconstruction's fingerprint (<c>iterative</c>, the library's
/// <c>IterativeFingerprint</c>): method, profile, IR strength with its noise ratio on water, "Loops: 2 raw-data, Ni image", what the noise
/// ratio is against, the strength note when a water check set the strength, and the engine's limited-kernel note. Empty for FBP and OS-SART.
/// </summary>
public static class IterativeDetails
{
    /// <summary>The label of the profile line's 2D note (Preview: both profiles run SAFIRE-style's 2D path).</summary>
    public const string Preview2DText = "IR preview (2D)";

    /// <summary>The Details rows of the fingerprint's iterative part; empty when there is none or it can't be read.</summary>
    public static IReadOnlyList<DetailRow> Rows(string? fingerprintJson)
    {
        if (string.IsNullOrWhiteSpace(fingerprintJson)) return [];
        try
        {
            using var document = JsonDocument.Parse(fingerprintJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("iterative", out var it)
                || it.ValueKind != JsonValueKind.Object)
                return [];
            var c = CultureInfo.CurrentCulture;
            var rows = new List<DetailRow>();
            var profile = Text(it, "profile") ?? "?";
            if (Text(it, "method") is { } method) rows.Add(new("Method", method));
            rows.Add(new("Profile", it.TryGetProperty("preview2D", out var p2) && p2.ValueKind == JsonValueKind.True ? $"{profile} · {Preview2DText}" : profile));
            if (Int(it, "strength") is { } strength)
            {
                var parsed = IterativeMethods.Parse(profile);
                rows.Add(new("Strength", parsed is { } m && strength is >= SiemensStyleIrSettings.MinStrength and <= SiemensStyleIrSettings.MaxStrength
                    ? IterativeMethods.StrengthLabel(m, strength)
                    : strength.ToString(c)));
            }
            if (Int(it, "rawLoops") is { } raw && Int(it, "imageLoops") is { } image)
                rows.Add(new("Loops", string.Create(c, $"{raw} raw-data, {image} image")));
            if (Int(it, "subSlicesPerSlice") is > 1 and var sub)
                rows.Add(new("Sub-slices", string.Create(c, $"{sub} × {SiemensStyleIr.AdmireSubSliceMm} mm per slice")));
            if (Text(it, "noiseRatioBasis") is { Length: > 0 } basis) rows.Add(new("Noise ratio against", basis));
            if (Text(it, "strengthNote") is { Length: > 0 } note) rows.Add(new("Strength note", note));
            if (Text(it, "limitedNote") is { Length: > 0 } limited) rows.Add(new("Limited (iterative)", limited));
            if (Text(it, "strengthTable") is { Length: > 0 } table) rows.Add(new("Strength table", table));
            return rows;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
}
