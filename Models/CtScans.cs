using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// One scan of a CT clinical protocol (glossary: CT scan): an acquisition with its own technique (scan type, position,
/// breathing, contrast phase, kV, mA or reference mAs, pitch, CTDIvol...) and its own recons. A routine chest is one scan
/// with several recons; a high-resolution chest has an inspiration, an expiration and a prone scan, each with its recons.
/// </summary>
public sealed record CtScan(IReadOnlyDictionary<string, string?> Values, IReadOnlyList<IReadOnlyDictionary<string, string?>> Recons)
{
    public string? this[string key] => Values.TryGetValue(key, out var v) ? v.NullIfBlank() : null;

    /// <summary>"Inhale", else the scan type, else "Scan".</summary>
    public string Title => this["label"] ?? this["scanMode"] ?? "Scan";

    /// <summary>A scan, not a Contrast or Pause row of the scan list.</summary>
    public bool IsScan => this["scanMode"] is not (CtParameters.Contrast or CtParameters.Pause);
}

/// <summary>
/// The scans and recons of CT clinical protocols (the CT scans decision). They are stored in the protocol's series rows, in
/// order: a row marked <c>row = scan</c> starts a scan and the <c>row = recon</c> rows after it are its recons, so the table
/// keeps its columns. Protocols saved before scans existed (technique on the protocol, one series table) are read as scans.
/// </summary>
public static class CtScans
{
    public const string RowKey = "row";
    public const string ScanRow = "scan";
    public const string ReconRow = "recon";

    private const string ScanSection = "Scan";

    public static readonly IReadOnlyList<string> ScanTypes = new[] { "Topogram", "Helical", "Axial", "Bolus tracking", "Dynamic" };

    /// <summary>What a scan is: its name, type, patient position, breathing and contrast phase (before the technique).</summary>
    public static readonly IReadOnlyList<ReferenceField> ScanSetup = new[]
    {
        new ReferenceField("label", "Scan name", ScanSection, Hint: "e.g. Inspiration, Arterial"),
        new ReferenceField("scanMode", "Scan type", ScanSection, ReferenceFieldKind.Choice, Choices: ScanTypes),
        new ReferenceField("position", "Patient position", ScanSection, ReferenceFieldKind.Choice, Choices: new[] { "Supine", "Prone", "Decubitus" }),
        new ReferenceField("breathing", "Breathing", ScanSection, ReferenceFieldKind.Choice,
            Choices: new[] { "Inspiration", "Expiration", "Free breathing", "Not applicable" }),
        new ReferenceField("phase", "Contrast phase", ScanSection, ReferenceFieldKind.Choice,
            Choices: new[] { "Non-contrast", "Arterial", "Portal venous", "Nephrographic", "Delayed", "Bolus triggered" }),
        new ReferenceField("delay", "Delay", ScanSection, ReferenceFieldKind.Number, "s", Hint: "after injection or trigger"),
        new ReferenceField("range", "Scan range", ScanSection, Hint: "e.g. lung apices to adrenals")
    };

    /// <summary>The ACR form's reconstruction values: on a scan they are its recons, not its technique.</summary>
    private static readonly HashSet<string> ReconParameters = new(StringComparer.OrdinalIgnoreCase) { "sliceThickness", "interval", "kernel", "iterative", "dfov" };

    /// <summary>A scan's values as a unit of <paramref name="make"/> shows them (its console's words); every value for none.</summary>
    public static IReadOnlyList<ReferenceField> Fields(string? make) =>
        ScanSetup.Concat(ClinicalProtocolFields.CtFor(make).Where(f => f.Key is not ("scanMode" or "level") && !ReconParameters.Contains(f.Key))).ToList();

    public static readonly IReadOnlyList<string> Planes = new[] { "Axial", "Coronal", "Sagittal", "Oblique", "MIP", "3D" };
    public static readonly IReadOnlyList<string> Windows = new[] { "Brain", "Soft tissue", "Lung", "Bone", "Mediastinum", "Liver", "Angio" };

    /// <summary>The recon table's columns, the kernel and iterative columns in the console's words (GE algorithm and ASiR-V, Philips filter and iDose...).</summary>
    public static IReadOnlyList<ClinicalProtocolFields.SeriesColumn> ReconColumns(string? make)
    {
        var vendor = ClinicalProtocolFields.CtVendor(make);
        var kernel = vendor switch { "GE" => "Algorithm", "Philips" => "Filter", _ => "Kernel" };
        var iterative = vendor switch
        {
            "Siemens" => "ADMIRE / SAFIRE", "GE" => "ASiR-V", "Philips" => "iDose / IMR", "Canon" => "AIDR 3D", _ => "Iterative"
        };
        return new ClinicalProtocolFields.SeriesColumn[]
        {
            new("name", "Recon"),
            new("plane", "Plane", Choices: Planes),
            new("thickness", "Slice (mm)", true),
            new("interval", "Interval (mm)", true),
            new("kernel", kernel),
            new("iterative", iterative),
            new("window", "Window", Choices: Windows),
            new("dfov", "DFOV (cm)", true),
            new("notes", "Notes")
        };
    }

    /// <summary>Every key a scan or recon row can hold (any make).</summary>
    public static readonly IReadOnlyList<string> RowKeys =
        new[] { RowKey }.Concat(Fields(null).Select(f => f.Key)).Concat(ReconColumns(null).Select(c => c.Key)).Concat(CtParameters.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // ------------------------------------------------------------------ reading and writing

    public static IReadOnlyList<CtScan> Read(ClinicalProtocol p) => Read(p.Series, p.Values);

    /// <summary>The scans the rows hold; rows of a protocol saved before scans existed are read with its technique <paramref name="values"/>.</summary>
    public static IReadOnlyList<CtScan> Read(IReadOnlyList<IReadOnlyDictionary<string, string?>> rows, IReadOnlyDictionary<string, string?> values)
    {
        var scans = new List<(Dictionary<string, string?> Values, List<IReadOnlyDictionary<string, string?>> Recons)>();
        if (rows.Any(r => Get(r, RowKey) is not null))
        {
            foreach (var row in rows)
            {
                var kind = Get(row, RowKey);
                if (string.Equals(kind, ScanRow, StringComparison.OrdinalIgnoreCase)) scans.Add((Clean(row), new()));
                else
                {
                    if (scans.Count == 0) scans.Add((Clean(new Dictionary<string, string?>()), new()));
                    scans[^1].Recons.Add(Clean(row));
                }
            }
        }
        else ReadOld(rows, values, scans);

        return scans.Select(s => new CtScan(s.Values, s.Recons)).ToList();
    }

    /// <summary>
    /// The series table of a protocol saved before scans: each Topogram, Helical, Axial or bolus tracking row is a scan, the
    /// others are recons of the scan before them (recons after a topogram, or before any scan, go to the main scan). The
    /// main scan is the first helical or axial one, else a new one; it takes the protocol's technique, and its first recon
    /// takes the protocol's reconstruction values it lacks.
    /// </summary>
    private static void ReadOld(IReadOnlyList<IReadOnlyDictionary<string, string?>> rows, IReadOnlyDictionary<string, string?> values,
        List<(Dictionary<string, string?> Values, List<IReadOnlyDictionary<string, string?>> Recons)> scans)
    {
        static bool Is(string? type, params string[] any) => any.Any(a => string.Equals(a, type, StringComparison.OrdinalIgnoreCase));
        var pending = new List<IReadOnlyDictionary<string, string?>>();
        var main = -1;
        foreach (var row in rows)
        {
            var type = Get(row, "type");
            var recon = Clean(new Dictionary<string, string?>
            {
                ["name"] = Get(row, "name"), ["thickness"] = Get(row, "slice"), ["interval"] = Get(row, "interval"),
                ["kernel"] = Get(row, "kernel"), ["iterative"] = Get(row, "iterative"),
                ["notes"] = Get(row, "notes") ?? (Is(type, "Reformat") ? "Reformat" : null)
            });
            if (Is(type, "Topogram", "Helical", "Axial", "Bolus tracking"))
            {
                var mode = ScanTypes.FirstOrDefault(s => Is(type, s)) ?? type;
                scans.Add((Clean(new Dictionary<string, string?> { ["label"] = Get(row, "name"), ["scanMode"] = mode }), new()));
                if (main < 0 && Is(type, "Helical", "Axial")) main = scans.Count - 1;
                // A scan row with anything beyond its name was its own recon too.
                if (recon.Keys.Any(k => k != "name")) scans[^1].Recons.Add(recon);
            }
            else if (recon.Count > 0)
            {
                if (scans.Count == 0 || Is(scans[^1].Values.GetValueOrDefault("scanMode"), "Topogram")) pending.Add(recon);
                else scans[^1].Recons.Add(recon);
            }
        }

        var fields = Fields(null).Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var technique = values.Where(v => fields.Contains(v.Key) && v.Value.NullIfBlank() is not null).ToList();
        var oldRecon = Clean(new Dictionary<string, string?>
        {
            ["thickness"] = Get(values, "sliceThickness"), ["interval"] = Get(values, "interval"), ["kernel"] = Get(values, "kernel"),
            ["iterative"] = Get(values, "iterative"), ["dfov"] = Get(values, "dfov")
        });
        var oldMode = Get(values, "scanMode");
        if (technique.Count == 0 && pending.Count == 0 && oldRecon.Count == 0 && oldMode is null) return;
        if (main < 0)
        {
            scans.Add((Clean(new Dictionary<string, string?>()), new()));
            main = scans.Count - 1;
        }

        var scan = scans[main];
        foreach (var (key, value) in technique) scan.Values.TryAdd(key, value);
        if (oldMode is not null) scan.Values.TryAdd("scanMode", ScanTypes.FirstOrDefault(s => Is(oldMode, s)) ?? oldMode);
        scan.Recons.InsertRange(0, pending);
        if (oldRecon.Count == 0) return;
        if (scan.Recons.Count == 0) scan.Recons.Add(oldRecon);
        else
        {
            var first = new Dictionary<string, string?>(scan.Recons[0], StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in oldRecon) first.TryAdd(key, value);
            scan.Recons[0] = first;
        }
    }

    /// <summary>The scans as series rows: each scan's row, then its recons' rows. Blank values, blank recons and blank scans with no recons are left out.</summary>
    public static List<IReadOnlyDictionary<string, string?>> ToRows(IEnumerable<CtScan> scans)
    {
        var rows = new List<IReadOnlyDictionary<string, string?>>();
        foreach (var scan in scans)
        {
            var recons = scan.Recons.Select(Clean).Where(r => r.Count > 0).ToList();
            var values = Clean(scan.Values);
            if (values.Count == 0 && recons.Count == 0) continue;
            rows.Add(Marked(ScanRow, values));
            rows.AddRange(recons.Select(r => Marked(ReconRow, r)));
        }

        return rows;
    }

    private static IReadOnlyDictionary<string, string?> Marked(string kind, IReadOnlyDictionary<string, string?> values)
    {
        var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { [RowKey] = kind };
        foreach (var (key, value) in values) row[key] = value;
        return row;
    }

    private static Dictionary<string, string?> Clean(IReadOnlyDictionary<string, string?> row) =>
        row.Where(kv => !string.Equals(kv.Key, RowKey, StringComparison.OrdinalIgnoreCase) && kv.Value.NullIfBlank() is not null)
            .ToDictionary(kv => kv.Key, kv => kv.Value.NullIfBlank(), StringComparer.OrdinalIgnoreCase);

    private static string? Get(IReadOnlyDictionary<string, string?> row, string key) => row.TryGetValue(key, out var v) ? v.NullIfBlank() : null;

    // ------------------------------------------------------------------ dose

    private static int Rank(CtdiStatus s) => s switch
    {
        CtdiStatus.ExceedsPassFail => 3,
        CtdiStatus.AboveReference => 2,
        CtdiStatus.BelowReference => 1,
        _ => 0
    };

    /// <summary>The protocol's dose check: its worst scan's (a scan over its level counts more than one below it).</summary>
    public static ClinicalDoseCheck Worst(ClinicalProtocol p)
    {
        var checks = Read(p).Where(s => s.IsScan).Select(s => p.CheckDose(s["ctdivol"], s["phantom"])).ToList();
        return checks.OrderByDescending(c => Rank(c.Status)).ThenByDescending(c => c.Ctdi ?? 0).FirstOrDefault() ?? p.CheckDose(null, null);
    }

    /// <summary>The highest CTDIvol of the protocol's scans, or null when none is recorded.</summary>
    public static double? MaxCtdi(ClinicalProtocol p) =>
        Read(p).Where(s => s.IsScan).Select(s => ReferenceModelSchema.TryParseNumber(s["ctdivol"], out var c) ? c : (double?)null).Max();

    /// <summary>The sum of the scans' DLPs, or null when none is recorded.</summary>
    public static double? TotalDlp(ClinicalProtocol p)
    {
        var dlps = Read(p).Where(s => s.IsScan).Select(s => ReferenceModelSchema.TryParseNumber(s["dlp"], out var d) ? d : (double?)null).OfType<double>().ToList();
        return dlps.Count == 0 ? null : dlps.Sum();
    }

    // ------------------------------------------------------------------ text

    /// <summary>"2. Expiration · Helical · Prone · 120 kV · ref. 90 mAs · 3.1 mGy".</summary>
    public static string ScanLine(CtScan s, int index)
    {
        // A Contrast row: "3. Contrast · Omnipaque 350 · 80 ml at 4 ml/s"; a Pause row: "5. Pause · 180 s".
        if (s["scanMode"] == CtParameters.Contrast)
            return string.Join(" · ", new[]
            {
                $"{index + 1}. {s.Title}", s["label"] is not null ? CtParameters.Contrast : null, s["cmName"],
                s["cmVolume"] is { } ml ? s["cmFlow"] is { } flow ? $"{ml} ml at {flow} ml/s" : $"{ml} ml" : null,
                s["saline"] == ConsoleValues.On && s["salineVolume"] is { } saline ? $"saline {saline} ml" : null
            }.Where(p => !string.IsNullOrWhiteSpace(p)));
        if (s["scanMode"] == CtParameters.Pause)
            return $"{index + 1}. {s.Title}" + (s["pauseTime"] is { } wait ? $" · {wait} s" : "");

        var tube = s["refMas"] is { } r ? $"ref. {r} mAs" : s["ma"] is { } ma ? $"{ma} mA" : s["effectiveMas"] is { } eff ? $"{eff} mAs" : null;
        var parts = new[]
        {
            $"{index + 1}. {s.Title}", s["label"] is not null ? s["scanMode"] : null, s["position"] is { } pos && pos != "Supine" ? pos : null,
            s["breathing"] is { } b && b != "Not applicable" ? b : null, s["phase"], s["kvp"] is { } kv ? $"{kv} kV" : null, tube,
            s["ctdivol"] is { } c ? $"{c} mGy" : null
        };
        return string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>"Lung · Axial · 1 mm · Br59 · ADMIRE 3".</summary>
    public static string ReconLine(IReadOnlyDictionary<string, string?> r)
    {
        var parts = new[] { Get(r, "name"), Get(r, "plane"), Get(r, "thickness") is { } t ? $"{t} mm" : null, Get(r, "kernel"), Get(r, "iterative"), Get(r, "window") };
        return string.Join(" · ", parts.Where(p => p is not null));
    }

    /// <summary>The protocol's scans, each followed by its recons (indented), one line each.</summary>
    public static IReadOnlyList<string> Lines(ClinicalProtocol p)
    {
        var lines = new List<string>();
        var scans = Read(p);
        for (var i = 0; i < scans.Count; i++)
        {
            lines.Add(ScanLine(scans[i], i));
            lines.AddRange(scans[i].Recons.Select(r => "      • " + ReconLine(r)));
        }

        return lines;
    }
}
