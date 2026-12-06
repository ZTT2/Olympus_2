using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// How a console shows a stored value in its own unit: GE receive bandwidth in ±kHz from the pixel bandwidth, Siemens
/// distance factor in % of the slice thickness from the gap in mm, Philips water-fat shift in pixels. Some need another
/// value first (<see cref="Needs"/>): the GE bandwidth needs the base resolution.
/// </summary>
public sealed record MrConvert(Func<double, MrValues, double> Show, Func<double, MrValues, double> Store, string Format, params string[] Needs)
{
    /// <summary>Every value this conversion needs is there (and above zero).</summary>
    public bool Ready(MrValues v) => Needs.All(k => v.Num(k) is { } n && n > 0);

    /// <summary>Fat and water differ by about 3.4 ppm: 144.8 Hz per tesla.</summary>
    private const double FatWaterHzPerTesla = 3.4e-6 * 42.577e6;

    public static readonly MrConvert Cm = new((mm, _) => mm / 10, (cm, _) => cm * 10, "0.#");
    public static readonly MrConvert Fraction = new((pct, _) => pct / 100, (f, _) => f * 100, "0.##");

    public static readonly MrConvert DistFactor = new((gap, v) => gap / v.Num("sliceThickness")!.Value * 100,
        (pct, v) => pct / 100 * v.Num("sliceThickness")!.Value, "0", "sliceThickness");

    public static readonly MrConvert GeBandwidth = new((hz, v) => hz * v.Num("baseRes")!.Value / 2000,
        (khz, v) => khz * 2000 / v.Num("baseRes")!.Value, "0.##", "baseRes");

    public static readonly MrConvert GePhaseMatrix = new((pct, v) => Math.Round(v.Num("baseRes")!.Value * pct / 100),
        (m, v) => m / v.Num("baseRes")!.Value * 100, "0", "baseRes");

    public static readonly MrConvert PhilipsWfs = new((hz, v) => FatWaterHzPerTesla * v.Num(MrValues.FieldStrength)!.Value / hz,
        (px, v) => FatWaterHzPerTesla * v.Num(MrValues.FieldStrength)!.Value / px, "0.###", MrValues.FieldStrength);

    public static readonly MrConvert PhilipsVoxelM = new((m, v) => v.Num("fovRead")!.Value / m, (mm, v) => Math.Round(v.Num("fovRead")!.Value / mm), "0.##", "fovRead");

    public static readonly MrConvert PhilipsVoxelP = new((pct, v) => v.Num("fovRead")!.Value / (v.Num("baseRes")!.Value * pct / 100),
        (mm, v) => v.Num("fovRead")!.Value / (mm * v.Num("baseRes")!.Value) * 100, "0.##", "fovRead", "baseRes");
}

/// <summary>
/// One value on a console's card: the stored parameter, in the console's words (<see cref="Label"/>, <see cref="Unit"/>), its
/// choices in the console's names (<see cref="Names"/>: stored choice → console name; a choice it lacks is not offered) and
/// the conversion to the console's unit.
/// </summary>
public sealed record MrEntry(string Key, string? Label = null, string? Unit = null, MrConvert? Convert = null,
    IReadOnlyDictionary<string, string>? Names = null, string? Hint = null)
{
    public MrParam Param => MrParameters.Get(Key);
    public string Text => Label ?? Param.Label;
    public string? UnitText => Unit ?? Param.Unit;
}

/// <summary>One sub-tab of a card: its values in two columns, as on the console.</summary>
public sealed record MrTab(string Name, IReadOnlyList<string> Left, IReadOnlyList<string> Right);

/// <summary>One parameter card (Routine, Contrast...). Some appear only for some scans (Siemens Diff. only for diffusion).</summary>
public sealed record MrCard(string Name, IReadOnlyList<MrTab> Tabs)
{
    public Func<MrValues, bool>? ShowWhen { get; init; }
}

/// <summary>A console's cards and words (Siemens, GE, Philips, or the plain words of no make).</summary>
public sealed record MrLayout(string Name, string TimeLabel, IReadOnlyList<MrCard> Cards, IReadOnlyDictionary<string, MrEntry> Entries)
{
    public MrEntry Entry(string key) => Entries.TryGetValue(key, out var e) ? e : new MrEntry(key);

    /// <summary>Every value the layout shows, the scan name and sequence (above the cards) and notes (below) included.</summary>
    public IReadOnlyList<string> Keys => MrCards.Above.Concat(Cards.SelectMany(c => c.Tabs).SelectMany(t => t.Left.Concat(t.Right))).Append("notes")
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The console's name for a sequence family ("tse", "FSE", "TSE").</summary>
    public string FamilyName(string? family) => family is null ? "" : Entry("family").Names?.GetValueOrDefault(family) ?? family;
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

    public static MrLayout For(string? layout) => layout switch
    {
        Siemens => SiemensLayout,
        Ge => GeLayout,
        Philips => PhilipsLayout,
        _ => PlainLayout
    };

    private static MrTab Tab(string name, string[] left, params string[] right) => new(name, left, right);
    private static string[] L(params string[] keys) => keys;
    private static MrCard Card(string name, params MrTab[] tabs) => new(name, tabs);

    private static Dictionary<string, string> Names(params (string Stored, string Shown)[] names) =>
        names.ToDictionary(n => n.Stored, n => n.Shown, StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, MrEntry> Entries(params MrEntry[] entries) => entries.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ Siemens syngo

    /// <summary>The Siemens cards and sub-tabs, as the console screenshots show them (Adjust Volume and Tx/Rx are set per patient, so they are left out).</summary>
    private static readonly IReadOnlyList<MrCard> SiemensCards = new[]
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

    private static readonly MrLayout SiemensLayout = new(Siemens, "TA", SiemensCards, Entries(
        new MrEntry("family", "Sequence", Names: Names(
            (MrParameters.SpinEcho, "se"), (MrParameters.Tse, "tse"), (MrParameters.SingleShotTse, "haste"), (MrParameters.Tse3D, "space"),
            (MrParameters.Gre, "gre"), (MrParameters.SpoiledGre, "fl (FLASH)"), (MrParameters.Mprage, "tfl (MPRAGE)"), (MrParameters.Vibe, "vibe"),
            (MrParameters.Ssfp, "trufi"), (MrParameters.EpiDiffusion, "ep2d_diff"), (MrParameters.Epi, "ep2d"), (MrParameters.Tof, "tof (fl3d)"),
            (MrParameters.PhaseContrast, "fl_pc"), (MrParameters.Swi, "swi"))),
        new MrEntry("label", "Protocol name"),
        new MrEntry("gap", "Dist. factor", "%", MrConvert.DistFactor),
        new MrEntry("autoAlign", "AutoAlign"),
        new MrEntry("ta", "TA"),
        new MrEntry("restoreMagn", "Restore magn."),
        new MrEntry("mtc", "MTC"),
        new MrEntry("echoes", "Contrasts"),
        new MrEntry("fatSup", "Fat suppr.", Names: Names(("None", "None"), (MrParameters.FatSat, "Fat sat."), ("SPAIR", "SPAIR"), ("STIR", "STIR"),
            ("Water excitation", "Water excit."), ("Dixon", "Dixon"))),
        new MrEntry("prep", Names: Names(("None", "None"), (MrParameters.SliceIr, "Slice-sel. IR"), (MrParameters.NonSelIr, "Non-sel. IR"),
            ("Saturation recovery", "Sat. recovery"), ("T2 prep", "T2 prep"))),
        new MrEntry("reconstruction", Names: Names(("Magnitude", "Magnitude"), ("Phase", "Phase"), ("Magnitude and phase", "Magn./Phase"), ("Real", "Real"))),
        new MrEntry("parallel", "PAT mode", Names: Names(("None", "None"), ("k-space (GRAPPA)", "GRAPPA"), ("Image (SENSE)", "mSENSE"),
            ("Compressed sensing", "Compressed Sensing"))),
        new MrEntry("accel", "Accel. factor PE"),
        new MrEntry("intensityCorr", "Prescan Normalize"),
        new MrEntry("distortionCorr", "Distortion Corr."),
        new MrEntry("satRegions", "Sat. regions"),
        new MrEntry("shim", "B0 Shim mode", Names: Names(("Default", "Tune up"), ("Patient", "Standard"), ("Volume", "Advanced"))),
        new MrEntry("trigger", "1st Signal/Mode", Names: Names(("None", "None"), ("ECG", "ECG/Trigger"), ("Pulse", "Pulse/Trigger"),
            ("Respiratory", "Resp/Trigger"), ("ECG retrospective", "ECG/Retro"))),
        new MrEntry("triggerDelay", "TD (trigger delay)"),
        new MrEntry("respControl", "Resp. control", Names: Names(("Off", "Off"), ("Breath-hold", "Breath-hold"), ("Navigator", "Trigger (PACE)"),
            ("Bellows trigger", "Bellows"))),
        new MrEntry("flowComp", "Flow comp.", Names: Names(("No", "No"), ("Read", "Read"), ("Slice", "Slice"), ("Read and slice", "Read+Slice"))),
        new MrEntry("diffMode", Names: Names(("3-scan trace", "3-Scan Trace"), ("4-scan trace", "4-Scan Trace"), ("Orthogonal", "Orthogonal"),
            ("Tensor (DTI)", "MDDW"))),
        new MrEntry("diffMaps", "Diff. maps"),
        new MrEntry("bValues", "b-value")));

    // ------------------------------------------------------------------ any make: the Siemens arrangement, plain words and units

    private static readonly MrLayout PlainLayout = new(Plain, "Scan time",
        SiemensCards.Select(c => c with
        {
            Tabs = c.Tabs.Select(t => t with { Left = Common(t.Left), Right = Common(t.Right) }).Where(t => t.Left.Count + t.Right.Count > 0).ToList()
        }).Where(c => c.Tabs.Count > 0).ToList(),
        new Dictionary<string, MrEntry>());

    /// <summary>The keys every console has (no make's own values).</summary>
    private static IReadOnlyList<string> Common(IEnumerable<string> keys) => keys.Where(k => MrParameters.Get(k).Vendor is null).ToList();
}
