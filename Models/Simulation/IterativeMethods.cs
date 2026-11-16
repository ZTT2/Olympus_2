using System;
using System.Globalization;
using Olympus.Simulation.Physics.Ct;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// The reconstruction methods as the Simulation page names and checks them (plan steps 8.7, 8.7b): their labels ("FBP", "OS-SART",
/// "SAFIRE-style", "ADMIRE-style"), the IR strength's noise ratio from the built-in strength table's targets ("3 · ≈ 67 % of FBP noise
/// (water)"), and the two rules a set-up or a reconstruction must meet before an iterative method can run: a Siemens-style kernel (the
/// I-kernel is derived from its calibration) and, for ADMIRE-style, a slice thickness that is a whole number of 1.25 mm sub-slices.
/// </summary>
public static class IterativeMethods
{
    public const string FbpLabel = "FBP", OsSartLabel = "OS-SART", SafireStyleLabel = "SAFIRE-style", AdmireStyleLabel = "ADMIRE-style";

    /// <summary>The IR strength a method starts at (Siemens' default, 3).</summary>
    public const int DefaultStrength = SiemensStyleIrSettings.DefaultStrength;

    /// <summary>Slack when a slice thickness is divided into 1.25 mm sub-slices (a typed 3.75 is a whole number of them).</summary>
    private const double SubSliceSlack = 1e-6;

    /// <summary>True for SAFIRE-style and ADMIRE-style.</summary>
    public static bool IsIterative(ReconstructionMethod method) => method is ReconstructionMethod.SafireStyle or ReconstructionMethod.AdmireStyle;

    /// <summary>"FBP", "OS-SART", "SAFIRE-style" or "ADMIRE-style".</summary>
    public static string Label(ReconstructionMethod method) => method switch
    {
        ReconstructionMethod.OsSart => OsSartLabel,
        ReconstructionMethod.SafireStyle => SafireStyleLabel,
        ReconstructionMethod.AdmireStyle => AdmireStyleLabel,
        _ => FbpLabel,
    };

    /// <summary>The method a stored label names ("SAFIRE-style", "OS-SART 12 × 20", "fbp"…); null when it names none.</summary>
    public static ReconstructionMethod? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        if (t.StartsWith("SAFIRE", StringComparison.OrdinalIgnoreCase)) return ReconstructionMethod.SafireStyle;
        if (t.StartsWith("ADMIRE", StringComparison.OrdinalIgnoreCase)) return ReconstructionMethod.AdmireStyle;
        if (t.StartsWith("OS", StringComparison.OrdinalIgnoreCase)) return ReconstructionMethod.OsSart;
        if (t.StartsWith("FBP", StringComparison.OrdinalIgnoreCase)) return ReconstructionMethod.Fbp;
        return null;
    }

    /// <summary>The engine profile of an iterative method.</summary>
    public static IrProfile ProfileOf(ReconstructionMethod method) =>
        method == ReconstructionMethod.AdmireStyle ? IrProfile.AdmireStyle : IrProfile.SafireStyle;

    /// <summary>The noise SD over FBP's that <paramref name="strength"/> aims at on the water cylinder (the built-in strength table's targets).</summary>
    public static double NoiseRatio(ReconstructionMethod method, int strength)
    {
        if (strength is < SiemensStyleIrSettings.MinStrength or > SiemensStyleIrSettings.MaxStrength)
            throw new ArgumentOutOfRangeException(nameof(strength), strength, "Strength must lie in 1–5.");
        return IrStrengthTable.BuiltIn.Profile(ProfileOf(method)).Targets[strength - SiemensStyleIrSettings.MinStrength];
    }

    /// <summary>A strength item: "3 · ≈ 67 % of FBP noise (water)".</summary>
    public static string StrengthLabel(ReconstructionMethod method, int strength) =>
        string.Create(CultureInfo.CurrentCulture, $"{strength} · ≈ {Math.Round(NoiseRatio(method, strength) * 100):0} % of FBP noise (water)");

    /// <summary>"SAFIRE-style 3" for an iterative method, else the method's label.</summary>
    public static string Summary(ReconstructionMethod method, int strength) =>
        IsIterative(method) ? string.Create(CultureInfo.CurrentCulture, $"{Label(method)} {strength}") : Label(method);

    /// <summary>
    /// Why <paramref name="method"/> can't reconstruct with <paramref name="kernel"/> at <paramref name="sliceThicknessMm"/>, or null: an
    /// iterative method needs a Siemens-style kernel, and ADMIRE-style a slice thickness that is a whole number of 1.25 mm sub-slices.
    /// </summary>
    public static string? Problem(ReconstructionMethod method, string? kernel, double sliceThicknessMm)
    {
        if (!IsIterative(method)) return null;
        if (FbpKernel.TryByName(kernel) is { } generic)
            return $"{Label(method)} needs a Siemens-style kernel (for example Br40f); {generic.Name} is a generic kernel.";
        if (method == ReconstructionMethod.AdmireStyle && !IsWholeSubSlices(sliceThicknessMm))
            return string.Create(CultureInfo.CurrentCulture,
                $"ADMIRE-style needs a slice thickness that is a multiple of {SiemensStyleIr.AdmireSubSliceMm} mm (1.25, 2.5, 3.75, 5 mm …); {sliceThicknessMm:0.###} mm is not.");
        return null;
    }

    /// <summary>True when <paramref name="sliceThicknessMm"/> is a whole number (≥ 1) of ADMIRE-style's 1.25 mm sub-slices.</summary>
    public static bool IsWholeSubSlices(double sliceThicknessMm)
    {
        var n = sliceThicknessMm / SiemensStyleIr.AdmireSubSliceMm;
        return double.IsFinite(n) && n >= 1 - SubSliceSlack && Math.Abs(n - Math.Round(n)) < SubSliceSlack;
    }
}
