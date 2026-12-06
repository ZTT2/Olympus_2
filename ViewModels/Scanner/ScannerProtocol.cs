using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Scanner;

/// <summary>
/// A CT protocol the scanner console can load (D279): Sim Rad's own for a body region, or a clinical protocol from a site library or a
/// unit (the protocol manager), turned into the console's technique and topogram. Values a clinical protocol leaves empty come from Sim
/// Rad's own protocol for the region.
/// </summary>
public sealed record ScannerProtocol(string Name, string Source, BodyRegion Region, CtTechnique Technique, TopogramPlanSetting Topogram)
{
    /// <summary>The source of Sim Rad's own protocols.</summary>
    public const string SimRadSource = "Sim Rad";

    public bool IsSimRad => Source == SimRadSource;

    public override string ToString() => $"{Name} · {Source}";

    /// <summary>Sim Rad's own protocol for a region.</summary>
    public static ScannerProtocol SimRad(BodyRegion region) =>
        new("Routine " + region.ToString().ToLowerInvariant(), SimRadSource, region, CtTechnique.For(region), TopogramPlanSetting.For(region));

    /// <summary>The console's region for a protocol manager body region; null for one the scanner room has no patient region for.</summary>
    public static BodyRegion? RegionOf(string? bodyRegion) => bodyRegion switch
    {
        "Head" => BodyRegion.Head,
        "Neck" => BodyRegion.Neck,
        "Chest" or "Cardiac" => BodyRegion.Chest,
        "Abdomen" => BodyRegion.Abdomen,
        "Pelvis" => BodyRegion.Pelvis,
        "Lower extremity" => BodyRegion.Legs,
        _ => null,
    };

    /// <summary>The body figure's name for a console region (Legs is Lower extremity there).</summary>
    public static string FigureRegion(BodyRegion region) => region == BodyRegion.Legs ? "Lower extremity" : region.ToString();

    /// <summary>A clinical CT protocol as the console runs it; null when its body region has no patient region in the scanner room.</summary>
    public static ScannerProtocol? From(ClinicalProtocol p, string source)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (p.Kind != ClinicalProtocolKind.Ct || RegionOf(p.BodyRegion) is not { } region) return null;
        var b = CtTechnique.For(region);
        // The main scan (the first helical or axial one, D278) holds the technique; its first recon the slice and kernel.
        var scans = CtScans.Read(p);
        var main = scans.FirstOrDefault(s => s["scanMode"] is "Helical" or "Axial") ?? scans.FirstOrDefault(s => s["scanMode"] != "Topogram");
        var recon = main?.Recons.FirstOrDefault();
        string? V(string key) => main?[key] ?? p[key];
        string? R(string key, string scanKey) => recon is not null && recon.TryGetValue(key, out var r) && !string.IsNullOrWhiteSpace(r) ? r : V(scanKey);
        double? Num(string key) => Number(V(key));
        var kv = Num("kvp") is { } k ? Nearest(CtTechnique.KvChoices, k) : b.Kv;
        var rotation = Num("rotation") is { } r ? Nearest(CtTechnique.RotationChoices, r) : b.RotationS;
        var pitch = Num("pitch") is { } pi ? Math.Clamp(pi, CtTechnique.MinPitch, CtTechnique.MaxPitch) : b.Pitch;
        var mas = Num("refMas") ?? Num("effectiveMas") ?? (Num("ma") is { } ma ? ma * rotation / pitch : null);
        var (rows, rowMm) = Collimation(V("collimation")) ?? (b.Rows, b.RowMm);
        var slice = Number(R("thickness", "sliceThickness")) is { } s ? Nearest(CtTechnique.SliceChoices, s) : b.SliceMm;
        var technique = b with
        {
            Kv = kv,
            RefMas = mas is { } m ? Math.Clamp(Math.Round(m), CtTechnique.MinRefMas, CtTechnique.MaxRefMas) : b.RefMas,
            Modulation = V("tcm") is { Length: > 0 } tcm ? !tcm.Equals("Off", StringComparison.OrdinalIgnoreCase) : b.Modulation,
            RotationS = rotation,
            Pitch = pitch,
            Rows = rows,
            RowMm = rowMm,
            SliceMm = Math.Max(slice, rowMm),
            Kernel = KernelOf(R("kernel", "kernel")) ?? b.Kernel,
            HeadPhantom = Phantom(V("phantom")) ?? b.HeadPhantom,
        };
        return new ScannerProtocol(p.Name, source, region, technique, TopogramPlanSetting.For(region));
    }

    /// <summary>A number at the start of a value ("0.984", "120 kV", "300"); null when there is none.</summary>
    private static double? Number(string? value)
    {
        var m = Regex.Match(value ?? "", @"\d+(?:[.,]\d+)?");
        return m.Success && double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static double Nearest(IReadOnlyList<double> choices, double value) => choices.MinBy(c => Math.Abs(c - value));

    /// <summary>"64 × 0.625" (or "64x0.6") as the console's nearest detector configuration.</summary>
    private static (int Rows, double RowMm)? Collimation(string? value)
    {
        var m = Regex.Match(value ?? "", @"(\d+)\s*[×xX*]\s*(\d+(?:[.,]\d+)?)");
        if (!m.Success) return null;
        var rows = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return CtTechnique.CollimationChoices.MinBy(c => Math.Abs(c.Rows - rows));
    }

    /// <summary>A kernel name as the console's nearest kernel: lung, bone (sharp), head or soft tissue.</summary>
    public static CtKernelChoice? KernelOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var n = name.Trim().ToUpperInvariant();
        if (n.Contains("LUNG") || n.StartsWith("BL", StringComparison.Ordinal) || n.Contains("B70") || n.Contains("FC5")) return CtKernelChoice.Lung;
        if (n.Contains("BONE") || n.Contains("SHARP") || n.StartsWith("BR6", StringComparison.Ordinal) || n.StartsWith("BR7", StringComparison.Ordinal))
            return CtKernelChoice.Bone;
        if (n.Contains("HEAD") || n.Contains("BRAIN") || n.StartsWith("H", StringComparison.Ordinal)) return CtKernelChoice.Head;
        return CtKernelChoice.SoftTissue;
    }

    private static bool? Phantom(string? value) =>
        value is null ? null
        : value.Contains("16", StringComparison.Ordinal) || value.Contains("head", StringComparison.OrdinalIgnoreCase) ? true
        : value.Contains("32", StringComparison.Ordinal) || value.Contains("body", StringComparison.OrdinalIgnoreCase) ? false
        : null;
}
