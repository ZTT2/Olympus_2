using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>How an MR parameter is entered: a number, words, a pick from a list, a switch, or a time (m:ss).</summary>
public enum MrParamKind
{
    Number,
    Text,
    Choice,
    Toggle,
    Duration
}

/// <summary>
/// One parameter of an MR scan (glossary: MR scan), stored once in physical units whatever the console (the MR scans
/// decision): TR in ms, slice gap in mm, pixel bandwidth in Hz/px. Each console's card layout (<see cref="MrCards"/>) shows it
/// in its own words and units. A parameter only one make's consoles have names that <see cref="Vendor"/>.
/// </summary>
public sealed record MrParam(string Key, string Label, MrParamKind Kind = MrParamKind.Number, string? Unit = null,
    IReadOnlyList<string>? Choices = null, string? Hint = null)
{
    /// <summary>Only this make's consoles have it (Siemens, GE or Philips); null for every console.</summary>
    public string? Vendor { get; init; }

    /// <summary>Shown only when this holds for the scan's values (TI only with an inversion pulse, as the consoles do); null: always.</summary>
    public Func<MrValues, bool>? ShowWhen { get; init; }
}

/// <summary>A scan's values as typed so far (and the protocol's field strength), for the show/hide rules and the unit conversions.</summary>
public sealed class MrValues
{
    public const string FieldStrength = "fieldStrength";

    private readonly IReadOnlyDictionary<string, string?> _values;

    public MrValues(IReadOnlyDictionary<string, string?> values) => _values = values;

    public string? this[string key] => _values.TryGetValue(key, out var v) ? v.NullIfBlank() : null;

    public double? Num(string key) => ReferenceModelSchema.TryParseNumber(this[key], out var n) ? n : null;

    public bool Is(string key, params string[] any) => this[key] is { } v && any.Any(a => string.Equals(a, v, StringComparison.OrdinalIgnoreCase));

    public bool On(string key) => Is(key, MrParameters.On);

    // ------------------------------------------------------------------ what the scan is (the consoles' own rules)

    public bool IsTse => Is("family", MrParameters.Tse, MrParameters.SingleShotTse, MrParameters.Tse3D);
    public bool IsEpi => Is("family", MrParameters.EpiDiffusion, MrParameters.Epi);
    public bool IsDiffusion => Is("family", MrParameters.EpiDiffusion);
    public bool IsSpinEcho => Is("family", MrParameters.SpinEcho);
    public bool Is3D => Is("dimension", "3D") || Is("family", MrParameters.Tse3D, MrParameters.Mprage, MrParameters.Vibe);
    public bool HasInversion => Is("prep", MrParameters.SliceIr, MrParameters.NonSelIr) || Is("family", MrParameters.Mprage);
}

/// <summary>
/// The MR parameter catalogue: every value an MR scan can hold, with the rules for when a console shows it. The card layouts
/// (<see cref="MrCards"/>) say where each console shows them, in its words and units.
/// </summary>
public static class MrParameters
{
    public const string On = "On";
    public const string Off = "Off";

    // Sequence families (canonical names; each console's names are in its layout)
    public const string SpinEcho = "Spin echo";
    public const string Tse = "Turbo spin echo";
    public const string SingleShotTse = "Single-shot TSE";
    public const string Tse3D = "3D TSE";
    public const string Gre = "Gradient echo";
    public const string SpoiledGre = "Spoiled gradient echo";
    public const string Mprage = "3D T1 inversion GRE (MPRAGE)";
    public const string Vibe = "3D T1 spoiled GRE (VIBE)";
    public const string Ssfp = "Balanced SSFP";
    public const string EpiDiffusion = "EPI diffusion";
    public const string Epi = "EPI (BOLD, perfusion)";
    public const string Tof = "TOF angiography";
    public const string PhaseContrast = "Phase contrast";
    public const string Swi = "Susceptibility-weighted";

    public static readonly IReadOnlyList<string> Families = new[]
        { SpinEcho, Tse, SingleShotTse, Tse3D, Gre, SpoiledGre, Mprage, Vibe, Ssfp, EpiDiffusion, Epi, Tof, PhaseContrast, Swi };

    public const string SliceIr = "Slice-selective IR";
    public const string NonSelIr = "Non-selective IR";
    public const string FatSat = "Fat sat (CHESS)";

    private static readonly Func<MrValues, bool> Tse2 = v => v.IsTse;
    private static readonly Func<MrValues, bool> Not3D = v => !v.Is3D;

    public static readonly IReadOnlyList<MrParam> All = new MrParam[]
    {
        // Routine and geometry
        new("label", "Scan name", MrParamKind.Text, Hint: "as on the console, e.g. t2_tse_sag"),
        new("family", "Sequence", MrParamKind.Choice, Choices: Families),
        new("dimension", "Dimension", MrParamKind.Choice, Choices: new[] { "2D", "3D" }),
        new("orientation", "Orientation", MrParamKind.Choice, Choices: new[] { "Transversal", "Sagittal", "Coronal", "Oblique", "3-plane" }),
        new("phaseDir", "Phase enc. dir.", MrParamKind.Choice, Choices: new[] { "A >> P", "P >> A", "R >> L", "L >> R", "H >> F", "F >> H" }),
        new("slices", "Slices", Hint: "per slab for 3D"),
        new("sliceThickness", "Slice thickness", Unit: "mm"),
        new("gap", "Slice gap", Unit: "mm") { ShowWhen = Not3D },
        new("fovRead", "FoV read", Unit: "mm"),
        new("fovPhase", "FoV phase", Unit: "%"),
        new("phaseOversampling", "Phase oversampling", Unit: "%"),
        new("concatenations", "Concatenations") { ShowWhen = Not3D },
        new("multiSliceMode", "Multi-slice mode", MrParamKind.Choice, Choices: new[] { "Interleaved", "Sequential", "Single shot" }) { ShowWhen = Not3D, Vendor = "Siemens" },
        new("autoAlign", "Auto alignment", MrParamKind.Text, Hint: "e.g. Head > Brain"),
        new("coilElements", "Coil elements", MrParamKind.Text, Hint: "e.g. HE1-4;NE1"),
        new("ta", "Scan time", MrParamKind.Duration, Hint: "m:ss, as the console shows it"),

        // Contrast
        new("tr", "TR", Unit: "ms"),
        new("te", "TE", MrParamKind.Text, "ms", Hint: "ms, or e.g. Min Full"),
        new("echoes", "Echoes"),
        new("prep", "Magn. preparation", MrParamKind.Choice, Choices: new[] { "None", SliceIr, NonSelIr, "Saturation recovery", "T2 prep" }),
        new("ti", "TI", Unit: "ms") { ShowWhen = v => v.HasInversion },
        new("freezeSuppressed", "Freeze suppressed tissue", MrParamKind.Toggle) { ShowWhen = v => v.HasInversion, Vendor = "Siemens" },
        new("td", "TD", Unit: "ms") { ShowWhen = Tse2, Vendor = "Siemens" },
        new("flip", "Flip angle", Unit: "°"),
        new("restoreMagn", "Driven equilibrium", MrParamKind.Toggle) { ShowWhen = Tse2 },
        new("mtc", "Magnetisation transfer", MrParamKind.Toggle),
        new("fatSup", "Fat suppression", MrParamKind.Choice, Choices: new[] { "None", FatSat, "SPAIR", "STIR", "Water excitation", "Dixon" }),
        new("fatSatMode", "Fat sat. mode", MrParamKind.Choice, Choices: new[] { "Weak", "Strong" }) { ShowWhen = v => v.Is("fatSup", FatSat), Vendor = "Siemens" },
        new("waterSup", "Water suppr.", MrParamKind.Choice, Choices: new[] { "None", "Water sat." }) { Vendor = "Siemens" },
        new("averages", "Averages"),
        new("averagingMode", "Averaging mode", MrParamKind.Choice, Choices: new[] { "Long term", "Short term" }) { Vendor = "Siemens" },
        new("measurements", "Measurements", Hint: "dynamic repeats"),
        new("pauseAfterMeas", "Pause after meas.", Unit: "s") { ShowWhen = v => v.Num("measurements") > 1 },
        new("reconstruction", "Reconstruction", MrParamKind.Choice, Choices: new[] { "Magnitude", "Phase", "Magnitude and phase", "Real" }),

        // Resolution
        new("baseRes", "Base resolution", Hint: "read matrix"),
        new("phaseRes", "Phase resolution", Unit: "%"),
        new("sliceRes", "Slice resolution", Unit: "%") { ShowWhen = v => v.Is3D, Vendor = "Siemens" },
        new("partialFourier", "Phase partial Fourier", MrParamKind.Choice, Choices: new[] { Off, "7/8", "6/8", "5/8", "4/8" }),
        new("interpolation", "Interpolation", MrParamKind.Toggle),
        new("parallel", "Parallel imaging", MrParamKind.Choice, Choices: new[] { "None", "k-space (GRAPPA)", "Image (SENSE)", "Compressed sensing" }),
        new("accel", "Acceleration factor") { ShowWhen = v => v["parallel"] is { } p && p != "None" },
        new("refLines", "Reference lines") { ShowWhen = v => v.Is("parallel", "k-space (GRAPPA)"), Vendor = "Siemens" },
        new("intensityCorr", "Intensity correction", MrParamKind.Toggle),
        new("distortionCorr", "Distortion correction", MrParamKind.Choice, Choices: new[] { Off, "2D", "3D" }),
        new("imageFilter", "Image filter", MrParamKind.Toggle) { Vendor = "Siemens" },
        new("normalize", "Normalize", MrParamKind.Toggle) { Vendor = "Siemens" },
        new("b1Filter", "B1 filter", MrParamKind.Toggle) { Vendor = "Siemens" },
        new("unfiltered", "Unfiltered images", MrParamKind.Toggle)
            { ShowWhen = v => v.On("imageFilter") || v.On("normalize") || v.On("b1Filter") || v.On("intensityCorr"), Vendor = "Siemens" },
        new("rawFilter", "Raw filter", MrParamKind.Toggle) { Vendor = "Siemens" },
        new("ellipticalFilter", "Elliptical filter", MrParamKind.Toggle) { Vendor = "Siemens" },

        // Geometry: saturation
        new("specialSat", "Special sat.", MrParamKind.Choice, Choices: new[] { "None", "Parallel F", "Parallel H", "Parallel F and H" }) { Vendor = "Siemens" },
        new("satRegions", "Saturation bands", Hint: "how many"),

        // System
        new("positioningMode", "Positioning mode", MrParamKind.Choice, Choices: new[] { "ISO", "FIX", "REF" }) { Vendor = "Siemens" },
        new("coilCombine", "Coil combine mode", MrParamKind.Choice, Choices: new[] { "Adaptive Combine", "Sum of Squares" }) { Vendor = "Siemens" },
        new("shim", "Shim", MrParamKind.Choice, Choices: new[] { "Default", "Patient", "Volume" }),
        new("noPhaseWrap", "No Phase Wrap", MrParamKind.Toggle) { Vendor = "GE" },
        new("tailoredRf", "Tailored RF", MrParamKind.Toggle) { ShowWhen = Tse2, Vendor = "GE" },
        new("foldOverSuppression", "Fold-over suppression", MrParamKind.Toggle) { Vendor = "Philips" },

        // Physio
        new("trigger", "Trigger", MrParamKind.Choice, Choices: new[] { "None", "ECG", "Pulse", "Respiratory", "ECG retrospective" }),
        new("triggerDelay", "Trigger delay", Unit: "ms") { ShowWhen = v => v["trigger"] is { } t && t != "None" },
        new("respControl", "Respiratory control", MrParamKind.Choice, Choices: new[] { Off, "Breath-hold", "Navigator", "Bellows trigger", "Respiratory compensation" }),
        new("flowComp", "Flow compensation", MrParamKind.Choice, Choices: new[] { "No", "Yes", "Read", "Slice", "Read and slice" }),

        // Inline (Siemens: images made on the scanner)
        new("subtract", "Subtract", MrParamKind.Toggle) { Vendor = "Siemens" },
        new("stdDev", "StdDev", MrParamKind.Toggle) { Vendor = "Siemens" },
        new("mip", "MIP", MrParamKind.Toggle),
        new("saveOriginal", "Save original images", MrParamKind.Toggle)
            { ShowWhen = v => v.On("subtract") || v.On("stdDev") || v.On("mip"), Vendor = "Siemens" },
        new("composing", "Inline composing", MrParamKind.Toggle) { Vendor = "Siemens" },
        new("diffMaps", "Diffusion maps", MrParamKind.Choice, Choices: new[] { "None", "ADC", "ADC and trace", "ADC, trace and FA" }) { ShowWhen = v => v.IsDiffusion },

        // Sequence
        new("bwPixel", "Bandwidth", Unit: "Hz/px"),
        new("echoSpacing", "Echo spacing", Unit: "ms") { ShowWhen = v => v.IsTse || v.IsEpi },
        new("etl", "Turbo factor", Hint: "echo train length") { ShowWhen = Tse2 },
        new("epiFactor", "EPI factor") { ShowWhen = v => v.IsEpi },
        new("rfPulse", "RF pulse type", MrParamKind.Choice, Choices: new[] { "Normal", "Fast", "Low SAR" }) { Vendor = "Siemens" },
        new("gradientMode", "Gradient mode", MrParamKind.Choice, Choices: new[] { "Normal", "Fast", "Whisper" }) { Vendor = "Siemens" },

        // Diffusion (a card of its own on the consoles, only for diffusion scans)
        new("diffMode", "Diffusion mode", MrParamKind.Choice, Choices: new[] { "3-scan trace", "4-scan trace", "Orthogonal", "Tensor (DTI)" }) { ShowWhen = v => v.IsDiffusion },
        new("diffDirections", "Diffusion directions") { ShowWhen = v => v.IsDiffusion },
        new("bValues", "b-values", MrParamKind.Text, "s/mm²", Hint: "e.g. 0, 500, 1000") { ShowWhen = v => v.IsDiffusion },

        new("notes", "Notes", MrParamKind.Text)
    };

    private static readonly Dictionary<string, MrParam> ByKey = All.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);

    public static MrParam Get(string key) => ByKey[key];

    public static bool Has(string key) => ByKey.ContainsKey(key);

    // ------------------------------------------------------------------ what the header shows

    /// <summary>The scan time: the one recorded (as the console showed it), else an estimate from TR and the phase lines (2D and 3D Cartesian scans only).</summary>
    public static (double Seconds, bool Estimate)? ScanSeconds(MrValues v)
    {
        if (v.Num("ta") is { } ta) return (ta, false);
        if (v.IsEpi || v.Is("family", SingleShotTse) || v.Num("tr") is not { } tr || v.Num("baseRes") is not { } baseRes) return null;
        var fourier = v["partialFourier"] is { } pf && pf.Split('/') is [var a, var b] && double.TryParse(a, out var n) && double.TryParse(b, out var d) && d > 0 ? n / d : 1;
        var lines = baseRes * (v.Num("phaseRes") ?? 100) / 100 * (v.Num("fovPhase") ?? 100) / 100 * (1 + (v.Num("phaseOversampling") ?? 0) / 100) * fourier;
        var shots = lines / (v.IsTse ? Math.Max(1, v.Num("etl") ?? 1) : 1) / Math.Max(1, v["parallel"] is { } p && p != "None" ? v.Num("accel") ?? 1 : 1);
        // A 3D scan repeats its phase lines for each partition (slices × slice resolution); an MPRAGE's TR is the time of one
        // whole inversion shot, which holds all its partitions, so it doesn't.
        var depth = v.Is("family", Mprage) ? 1
            : v.Is3D ? Math.Max(1, Math.Ceiling(Math.Max(1, v.Num("slices") ?? 1) * (v.Num("sliceRes") ?? 100) / 100))
            : Math.Max(1, v.Num("concatenations") ?? 1);
        var repeats = (v.Num("averages") ?? 1) * Math.Max(1, v.Num("measurements") ?? 1) * depth;
        var seconds = tr / 1000 * Math.Ceiling(shots) * repeats;
        return seconds > 0 && double.IsFinite(seconds) ? (seconds, true) : null;
    }

    /// <summary>"3:29".</summary>
    public static string Clock(double seconds)
    {
        var s = (int)Math.Round(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    /// <summary>Reads "3:29" (m:ss) or a number of minutes ("3.5") as seconds; null when it is neither.</summary>
    public static double? ParseClock(string? text)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        if (t.Split(':') is [var m, var s] && int.TryParse(m, NumberStyles.None, CultureInfo.InvariantCulture, out var min)
                                            && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var sec) && sec < 60)
            return min * 60 + sec;
        return NumberText.ParseTyped(t, CultureInfo.CurrentCulture).Value is { } minutes && minutes >= 0 ? Math.Round(minutes * 60) : null;
    }

    /// <summary>The acquired voxel, read × phase × slice: "0.8 × 1.0 × 3.0 mm", or null without FoV, base resolution and slice thickness.</summary>
    public static string? VoxelText(MrValues v)
    {
        if (v.Num("fovRead") is not { } fov || v.Num("baseRes") is not { } baseRes || baseRes <= 0 || v.Num("sliceThickness") is not { } slice) return null;
        var read = fov / baseRes;
        var phase = fov / (baseRes * (v.Num("phaseRes") ?? 100) / 100);
        return string.Create(CultureInfo.CurrentCulture, $"{read:0.0#} × {phase:0.0#} × {slice:0.0#} mm");
    }

    /// <summary>A number as stored: a point, at most three decimals.</summary>
    public static string Stored(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);
}
