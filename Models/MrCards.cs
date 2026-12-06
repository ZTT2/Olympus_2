using System;
using System.Collections.Generic;
using System.Linq;
using static Olympus_2.Models.ConsoleBuild;

namespace Olympus_2.Models;

/// <summary>
/// The MR consoles' own units: GE receive bandwidth in ±kHz from the pixel bandwidth, Siemens distance factor in % of the
/// slice thickness from the gap in mm, Philips water-fat shift in pixels. Some need another value first: the GE bandwidth
/// needs the base resolution.
/// </summary>
public static class MrConvert
{
    /// <summary>Fat and water differ by about 3.4 ppm: 144.8 Hz per tesla.</summary>
    private const double FatWaterHzPerTesla = 3.4e-6 * 42.577e6;

    public static readonly ConsoleConvert Cm = ConsoleConvert.Cm;
    public static readonly ConsoleConvert Fraction = ConsoleConvert.Fraction;

    public static readonly ConsoleConvert DistFactor = new((gap, v) => gap / v.Num("sliceThickness")!.Value * 100,
        (pct, v) => pct / 100 * v.Num("sliceThickness")!.Value, "0", "sliceThickness");

    public static readonly ConsoleConvert GeBandwidth = new((hz, v) => hz * v.Num("baseRes")!.Value / 2000,
        (khz, v) => khz * 2000 / v.Num("baseRes")!.Value, "0.##", "baseRes");

    public static readonly ConsoleConvert GePhaseMatrix = new((pct, v) => Math.Round(v.Num("baseRes")!.Value * pct / 100),
        (m, v) => m / v.Num("baseRes")!.Value * 100, "0", "baseRes");

    public static readonly ConsoleConvert PhilipsWfs = new((hz, v) => FatWaterHzPerTesla * v.Num(ConsoleValues.FieldStrength)!.Value / hz,
        (px, v) => FatWaterHzPerTesla * v.Num(ConsoleValues.FieldStrength)!.Value / px, "0.###", ConsoleValues.FieldStrength);

    public static readonly ConsoleConvert PhilipsVoxelM = new((m, v) => v.Num("fovRead")!.Value / m, (mm, v) => Math.Round(v.Num("fovRead")!.Value / mm), "0.##", "fovRead");

    public static readonly ConsoleConvert PhilipsVoxelP = new((pct, v) => v.Num("fovRead")!.Value / (v.Num("baseRes")!.Value * pct / 100),
        (mm, v) => v.Num("fovRead")!.Value / (mm * v.Num("baseRes")!.Value) * 100, "0.##", "fovRead", "baseRes");
}

/// <summary>
/// The parameter cards of each make's MR console (the MR scans decision): Siemens syngo (Routine, Contrast, Resolution,
/// Geometry, System, Physio, Inline, Sequence, with their sub-tabs, as Zack's console screenshots show), GE SIGNA scan
/// prescription panels and Philips ExamCard tabs. The same stored value can sit on several cards, as on the consoles
/// (TR is on Routine, Contrast and Geometry). A site library protocol of no single make uses the Siemens arrangement with
/// plain words and physical units.
/// </summary>
public static partial class MrCards
{
    public const string Siemens = "Siemens";
    public const string Ge = "GE";
    public const string Philips = "Philips";
    public const string Plain = "Any make";

    public static readonly IReadOnlyList<string> Layouts = new[] { Siemens, Ge, Philips, Plain };

    /// <summary>Shown above the cards for every console: the scan's name and its sequence.</summary>
    public static readonly IReadOnlyList<string> Above = new[] { "label", "family" };

    /// <summary>The layout a unit of <paramref name="make"/> uses (Canon and others: the plain one).</summary>
    public static string LayoutFor(string? make) => ClinicalProtocolFields.CtVendor(make) switch
    {
        "Siemens" => Siemens,
        "GE" => Ge,
        "Philips" => Philips,
        _ => Plain
    };

    public static ConsoleLayout For(string? layout) => layout switch
    {
        Siemens => SiemensLayout,
        Ge => GeLayout,
        Philips => PhilipsLayout,
        _ => PlainLayout
    };


    // ------------------------------------------------------------------ Siemens syngo

    /// <summary>The Siemens cards and sub-tabs, as the console screenshots show them (Adjust Volume and Tx/Rx are set per patient, so they are left out).</summary>
    private static readonly IReadOnlyList<ConsoleCard> SiemensCards = new[]
    {
        Card("Routine",
            Tab("Routine", L("slices", "gap", "orientation", "phaseDir", "autoAlign", "phaseOversampling"),
                "fovRead", "fovPhase", "sliceThickness", "tr", "te", "averages", "concatenations", "coilElements", "ta")),
        Card("Contrast",
            Tab("Common", L("tr", "te", "td", "mtc", "prep", "ti", "freezeSuppressed", "flip"), "fatSup", "fatSatMode", "waterSup", "restoreMagn", "echoes"),
            Tab("Dynamic", L("averages", "averagingMode", "reconstruction"), "measurements", "pauseAfterMeas")),
        Card("Resolution",
            Tab("Common", L("fovRead", "fovPhase", "sliceThickness", "baseRes", "phaseRes", "sliceRes", "partialFourier"), "interpolation"),
            Tab("iPAT", L("parallel", "accel", "refLines")),
            Tab("Filter Image", L("imageFilter", "distortionCorr"), "intensityCorr", "unfiltered", "normalize", "b1Filter"),
            Tab("Filter Rawdata", L("rawFilter", "ellipticalFilter"))),
        Card("Geometry",
            Tab("Common", L("slices", "gap", "orientation", "phaseDir", "phaseOversampling"),
                "fovRead", "fovPhase", "sliceThickness", "tr", "multiSliceMode", "concatenations"),
            Tab("AutoAlign", L("autoAlign")),
            Tab("Saturation", L("fatSup", "fatSatMode", "waterSup"), "specialSat", "satRegions")),
        Card("System",
            Tab("Coils", L("coilElements")),
            Tab("Miscellaneous", L("positioningMode"), "coilCombine"),
            Tab("Adjustments", L("shim"))),
        Card("Physio",
            Tab("Signal1", L("trigger", "triggerDelay")),
            Tab("PACE", L("respControl"))),
        Card("Inline",
            Tab("Common", L("subtract", "measurements"), "stdDev", "saveOriginal"),
            Tab("MIP", L("mip")),
            Tab("Composing", L("composing"))),
        Card("Sequence",
            Tab("Part 1", L("dimension", "flowComp", "echoSpacing"), "bwPixel", "etl", "epiFactor"),
            Tab("Part 2", L("rfPulse", "gradientMode"))),
        Card("Diff.", Tab("Neuro", L("diffMode", "diffDirections", "bValues"), "diffMaps")) with { ShowWhen = v => v.IsDiffusion }
    };

    private static readonly ConsoleLayout SiemensLayout = Layout(Siemens, "TA", SiemensCards, Entries(
        new ConsoleEntry("family", "Sequence", Names: Names(
            (MrParameters.SpinEcho, "se"), (MrParameters.Tse, "tse"), (MrParameters.SingleShotTse, "haste"), (MrParameters.Tse3D, "space"),
            (MrParameters.Gre, "gre"), (MrParameters.SpoiledGre, "fl (FLASH)"), (MrParameters.Mprage, "tfl (MPRAGE)"), (MrParameters.Vibe, "vibe"),
            (MrParameters.Ssfp, "trufi"), (MrParameters.EpiDiffusion, "ep2d_diff"), (MrParameters.Epi, "ep2d"), (MrParameters.Tof, "tof (fl3d)"),
            (MrParameters.PhaseContrast, "fl_pc"), (MrParameters.Swi, "swi"))),
        new ConsoleEntry("label", "Protocol name"),
        new ConsoleEntry("gap", "Dist. factor", "%", MrConvert.DistFactor),
        new ConsoleEntry("autoAlign", "AutoAlign"),
        new ConsoleEntry("ta", "TA"),
        new ConsoleEntry("restoreMagn", "Restore magn."),
        new ConsoleEntry("mtc", "MTC"),
        new ConsoleEntry("echoes", "Contrasts"),
        new ConsoleEntry("fatSup", "Fat suppr.", Names: Names(("None", "None"), (MrParameters.FatSat, "Fat sat."), ("SPAIR", "SPAIR"), ("STIR", "STIR"),
            ("Water excitation", "Water excit."), ("Dixon", "Dixon"))),
        new ConsoleEntry("prep", Names: Names(("None", "None"), (MrParameters.SliceIr, "Slice-sel. IR"), (MrParameters.NonSelIr, "Non-sel. IR"),
            ("Saturation recovery", "Sat. recovery"), ("T2 prep", "T2 prep"))),
        new ConsoleEntry("reconstruction", Names: Names(("Magnitude", "Magnitude"), ("Phase", "Phase"), ("Magnitude and phase", "Magn./Phase"), ("Real", "Real"))),
        new ConsoleEntry("parallel", "PAT mode", Names: Names(("None", "None"), ("k-space (GRAPPA)", "GRAPPA"), ("Image (SENSE)", "mSENSE"),
            ("Compressed sensing", "Compressed Sensing"))),
        new ConsoleEntry("accel", "Accel. factor PE"),
        new ConsoleEntry("intensityCorr", "Prescan Normalize"),
        new ConsoleEntry("distortionCorr", "Distortion Corr."),
        new ConsoleEntry("satRegions", "Sat. regions"),
        new ConsoleEntry("shim", "B0 Shim mode", Names: Names(("Default", "Tune up"), ("Patient", "Standard"), ("Volume", "Advanced"))),
        new ConsoleEntry("trigger", "1st Signal/Mode", Names: Names(("None", "None"), ("ECG", "ECG/Trigger"), ("Pulse", "Pulse/Trigger"),
            ("Respiratory", "Resp/Trigger"), ("ECG retrospective", "ECG/Retro"))),
        new ConsoleEntry("triggerDelay", "TD (trigger delay)"),
        new ConsoleEntry("respControl", "Resp. control", Names: Names(("Off", "Off"), ("Breath-hold", "Breath-hold"), ("Navigator", "Trigger (PACE)"),
            ("Bellows trigger", "Bellows"))),
        new ConsoleEntry("flowComp", "Flow comp.", Names: Names(("No", "No"), ("Read", "Read"), ("Slice", "Slice"), ("Read and slice", "Read+Slice"))),
        new ConsoleEntry("diffMode", Names: Names(("3-scan trace", "3-Scan Trace"), ("4-scan trace", "4-Scan Trace"), ("Orthogonal", "Orthogonal"),
            ("Tensor (DTI)", "MDDW"))),
        new ConsoleEntry("diffMaps", "Diff. maps"),
        new ConsoleEntry("bValues", "b-value")));

    // ------------------------------------------------------------------ any make: the Siemens arrangement, plain words and units

    private static readonly ConsoleLayout PlainLayout = Layout(Plain, "Scan time", ConsoleBuild.Plain(SiemensCards, MrParameters.Catalogue),
        new Dictionary<string, ConsoleEntry>());

    /// <summary>A console's layout of MR scans: the scan name and sequence above the cards, notes below.</summary>
    /// <remarks>The keys are written out here: the partial files' static fields are set in no fixed order.</remarks>
    private static ConsoleLayout Layout(string name, string timeLabel, IReadOnlyList<ConsoleCard> cards, IReadOnlyDictionary<string, ConsoleEntry> entries) =>
        new(name, MrParameters.Catalogue, new[] { "label", "family" }, cards, entries) { TimeLabel = timeLabel };
}
