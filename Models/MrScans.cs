using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>One scan of an MR clinical protocol (glossary: MR scan): its parameters, stored once in physical units.</summary>
public sealed record MrScan(IReadOnlyDictionary<string, string?> Values)
{
    public string? this[string key] => Values.TryGetValue(key, out var v) ? v.NullIfBlank() : null;

    /// <summary>"t2_tse_sag", else the sequence, else "Scan".</summary>
    public string Title => this["label"] ?? this["family"] ?? "Scan";
}

/// <summary>
/// The scans of MR clinical protocols (the MR scans decision). Each scan is one series row marked <c>row = scan</c>, holding
/// its parameters in physical units. Protocols saved before scans (a sequence table: plane, TR, TE, FOV in cm, matrix,
/// NEX, bandwidth in kHz, time in minutes) are read as scans.
/// </summary>
public static partial class MrScans
{
    public const string RowKey = CtScans.RowKey;
    public const string ScanRow = CtScans.ScanRow;

    /// <summary>Every key a scan row can hold.</summary>
    public static readonly IReadOnlyList<string> RowKeys = new[] { RowKey }.Concat(MrParameters.All.Select(p => p.Key)).ToList();

    public static IReadOnlyList<MrScan> Read(ClinicalProtocol p) => Read(p.Series);

    public static IReadOnlyList<MrScan> Read(IReadOnlyList<IReadOnlyDictionary<string, string?>> rows) =>
        rows.Any(r => Get(r, RowKey) is not null)
            ? rows.Select(r => new MrScan(Clean(r))).Where(s => s.Values.Count > 0).ToList()
            : rows.Select(FromSequence).Where(s => s.Values.Count > 0).ToList();

    /// <summary>The scans as series rows, blank values and blank scans left out.</summary>
    public static List<IReadOnlyDictionary<string, string?>> ToRows(IEnumerable<MrScan> scans)
    {
        var rows = new List<IReadOnlyDictionary<string, string?>>();
        foreach (var values in scans.Select(s => Clean(s.Values)).Where(v => v.Count > 0))
        {
            var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { [RowKey] = ScanRow };
            foreach (var (key, value) in values) row[key] = value;
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>The columns of the sequence table protocols had before scans (and the order rows pasted from a spreadsheet use).</summary>
    public static IReadOnlyList<string> SequenceColumns => ClinicalProtocolFields.MrSequences.Select(c => c.Key).ToList();

    /// <summary>
    /// A row of the sequence table protocols had before scans, as a scan: plane to orientation, type to sequence, FOV in cm to
    /// mm, "256x192" to base and phase resolution, NEX to averages, the time in minutes to the scan time, and the bandwidth in
    /// ±kHz to the pixel bandwidth (kept in the notes when there is no matrix to convert it with).
    /// </summary>
    public static MrScan FromSequence(IReadOnlyDictionary<string, string?> row)
    {
        var v = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var plane = Get(row, "plane");
        v["label"] = string.Join(" ", new[] { plane, Get(row, "name") }.OfType<string>()).NullIfBlank();
        v["orientation"] = plane?.ToUpperInvariant() switch
        {
            "AX" => "Transversal", "SAG" => "Sagittal", "COR" => "Coronal", "OBL" => "Oblique", _ => null
        };
        if (string.Equals(plane, "3D", StringComparison.OrdinalIgnoreCase)) v["dimension"] = "3D";
        switch (Get(row, "type")?.ToUpperInvariant())
        {
            case "SE": v["family"] = MrParameters.SpinEcho; break;
            case "FSE": v["family"] = MrParameters.Tse; break;
            case "IR": v["family"] = MrParameters.SpinEcho; v["prep"] = MrParameters.SliceIr; break;
            case "IR-FSE": v["family"] = MrParameters.Tse; v["prep"] = MrParameters.SliceIr; break;
            case "GRE": v["family"] = MrParameters.Gre; break;
            case "SSFP": v["family"] = MrParameters.Ssfp; break;
            case "EPI": v["family"] = MrParameters.Epi; break;
            case "SE-EPI": v["family"] = MrParameters.EpiDiffusion; break;
            case { } other: v["family"] = Get(row, "type"); break;
        }

        foreach (var (from, to) in new[] { ("tr", "tr"), ("te", "te"), ("ti", "ti"), ("flip", "flip"), ("etl", "etl"), ("slice", "sliceThickness"),
                     ("gap", "gap"), ("nex", "averages") })
            v[to] = Get(row, from);
        // What can't be read as a number ("24x18", "about 4") is kept in the notes, never dropped.
        var notes = new List<string>();
        if (Number(row, "fov") is { } fovCm) v["fovRead"] = MrParameters.Stored(fovCm * 10);
        else if (Get(row, "fov") is { } fovText) notes.Add($"FOV {fovText} cm");
        var matrix = Get(row, "matrix");
        double? baseRes = null;
        if (matrix is not null && MatrixPattern().Match(matrix) is { Success: true } m)
        {
            baseRes = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var phase = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            v["baseRes"] = MrParameters.Stored(baseRes.Value);
            if (baseRes > 0) v["phaseRes"] = MrParameters.Stored(phase / baseRes.Value * 100);
        }
        else if (matrix is not null) notes.Add($"Matrix {matrix}");

        if (Number(row, "bandwidth") is { } khz)
        {
            if (baseRes > 0) v["bwPixel"] = MrParameters.Stored(khz * 2000 / baseRes.Value);
            else notes.Add($"Bandwidth ±{Get(row, "bandwidth")} kHz");
        }
        else if (Get(row, "bandwidth") is { } bwText) notes.Add($"Bandwidth {bwText} kHz");

        if (Number(row, "time") is { } minutes) v["ta"] = MrParameters.Stored(Math.Round(minutes * 60));
        else if (MrParameters.ParseClock(Get(row, "time")) is { } seconds) v["ta"] = MrParameters.Stored(seconds);
        else if (Get(row, "time") is { } timeText) notes.Add($"Time {timeText}");
        if (notes.Count > 0) v["notes"] = string.Join("; ", notes);
        return new MrScan(Clean(v));
    }

    [GeneratedRegex(@"^\s*(\d+)\s*[x×X*]\s*(\d+)")]
    private static partial Regex MatrixPattern();

    private static double? Number(IReadOnlyDictionary<string, string?> row, string key) =>
        ReferenceModelSchema.TryParseNumber(Get(row, key), out var n) ? n : null;

    private static Dictionary<string, string?> Clean(IReadOnlyDictionary<string, string?> row) =>
        row.Where(kv => !string.Equals(kv.Key, RowKey, StringComparison.OrdinalIgnoreCase) && kv.Value.NullIfBlank() is not null)
            .ToDictionary(kv => kv.Key, kv => kv.Value.NullIfBlank(), StringComparer.OrdinalIgnoreCase);

    private static string? Get(IReadOnlyDictionary<string, string?> row, string key) => row.TryGetValue(key, out var v) ? v.NullIfBlank() : null;

    // ------------------------------------------------------------------ totals and text

    /// <summary>The scan's time in seconds (recorded, else estimated) and whether it is an estimate.</summary>
    public static (double Seconds, bool Estimate)? Time(MrScan scan) => MrParameters.ScanSeconds(new ConsoleValues(scan.Values));

    /// <summary>The protocol's total scan time in minutes (each scan's recorded time, else its estimate), or null when none is known.</summary>
    public static double? TotalMinutes(ClinicalProtocol p)
    {
        var times = Read(p).Select(Time).OfType<(double Seconds, bool Estimate)>().ToList();
        return times.Count == 0 ? null : times.Sum(t => t.Seconds) / 60;
    }

    /// <summary>"2. t2_tse_sag · Turbo spin echo · Sagittal · TR 3450 · TE 38 · 3 mm · 3:29".</summary>
    public static string ScanLine(MrScan s, int index)
    {
        var time = Time(s) is { } t ? (t.Estimate ? "≈ " : "") + MrParameters.Clock(t.Seconds) : null;
        var parts = new[]
        {
            $"{index + 1}. {s.Title}", s["label"] is not null ? s["family"] : null, s["orientation"], s["prep"] is { } prep && prep != "None" ? prep : null,
            s["tr"] is { } tr ? $"TR {tr}" : null, s["te"] is { } te ? $"TE {te}" : null, s["ti"] is { } ti ? $"TI {ti}" : null,
            s["sliceThickness"] is { } sl ? $"{sl} mm" : null, time
        };
        return string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    public static IReadOnlyList<string> Lines(ClinicalProtocol p) => Read(p).Select(ScanLine).ToList();
}
