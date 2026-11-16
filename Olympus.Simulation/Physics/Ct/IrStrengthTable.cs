using System.Text.Json.Serialization;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The iterative strength table, <c>Resources/kernels/ir-strength.json</c> (plan step 5.9c, addendum §2.5): per profile and kernel shape
/// group, κ for strengths S1–S5 as a smooth function of ρ50 × pixel size and pixel size (<see cref="IrStrengthFit"/>), fitted to a
/// calibration grid on the 200 mm water cylinder (<see cref="IrStrengthCalibration"/>) so that the final slice's noise SD over FBP's
/// meets the profile's targets. Written by <c>tools/IrStrengthCal</c>; the grid points and their solved κ are kept in the file next to the fit.
/// </summary>
public sealed record IrStrengthTable(int SchemaVersion, string Key, int Version, string Description, IReadOnlyList<IrStrengthProfileTable> Profiles)
{
    /// <summary>The schema version this build reads.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Embedded-resource name of the built-in table.</summary>
    public const string ResourceName = "Olympus.Simulation.Resources.kernels.ir-strength.json";

    private const string What = "iterative strength table";

    private static readonly Lazy<IrStrengthTable> LazyBuiltIn = new(() => Read(BuiltInDefinitions.ReadResource(ResourceName)));

    /// <summary>The built-in table (read and validated once).</summary>
    public static IrStrengthTable BuiltIn => LazyBuiltIn.Value;

    /// <summary>The table's identity, <c>key@version</c> (part of the engine's stage keys and the fingerprint).</summary>
    [JsonIgnore]
    public string KeyAtVersion => $"{Key}@{Version}";

    /// <summary>Reads and validates a table; refuses a newer schema version (<see cref="SchemaVersionException"/>).</summary>
    public static IrStrengthTable Read(string json)
    {
        SimulationJson.CheckSchemaVersion(json, CurrentSchemaVersion, What);
        IrStrengthTable t = SimulationJson.Read<IrStrengthTable>(json, What);
        t.Validate();
        return t;
    }

    /// <summary>The profile's entry; throws <see cref="ArgumentException"/> when the table has none.</summary>
    public IrStrengthProfileTable Profile(IrProfile profile) =>
        Profiles.FirstOrDefault(p => p.Profile == profile) ?? throw new ArgumentException($"The {What} {KeyAtVersion} has no {profile} entry.", nameof(profile));

    /// <summary>
    /// κ of <paramref name="strength"/> for <paramref name="kernel"/> on pixels of <paramref name="pixelSpacingMm"/> (mm) with
    /// <paramref name="imageLoops"/> image loops (null: the rule's, <see cref="SiemensStyleIr.ImageLoopsFor"/>): the fit of the kernel's
    /// shape group (<see cref="IrStrengthGroup.Kappa"/>).
    /// </summary>
    public double Kappa(IrProfile profile, KernelCalibration kernel, double pixelSpacingMm, int strength, int? imageLoops = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        IrStrengthProfileTable p = Profile(profile);
        (IrStrengthGroup group, int shape) = p.Group(kernel);
        int ni = imageLoops ?? SiemensStyleIr.ImageLoopsFor(kernel.AimRho50LpPerCm, pixelSpacingMm, p.Calibration.RawLoops);
        return group.Kappa(IrStrengthFit.Rho50TimesPixel(kernel.AimRho50LpPerCm, pixelSpacingMm), pixelSpacingMm, shape, ni, strength, p.FitForm, p.Calibration.RawLoops);
    }

    /// <summary>Throws <see cref="InvalidDataException"/> naming the first inconsistency.</summary>
    public void Validate()
    {
        RegistryKeys.CheckKey(Key, Version, What);
        if (Profiles.Count == 0 || Profiles.Select(p => p.Profile).Distinct().Count() != Profiles.Count)
            throw new InvalidDataException($"The {What} needs one entry per profile.");
        foreach (IrStrengthProfileTable p in Profiles) p.Validate(What);
    }
}

/// <summary>
/// One profile's strengths: the noise-SD ratio targets, the unit calibration key the grid ran on, the calibration settings, the fit form
/// and the shape groups.
/// </summary>
/// <param name="Profile">The profile.</param>
/// <param name="Targets">Noise SD over FBP's on the water cylinder for S1–S5.</param>
/// <param name="TargetsSource">Where the targets come from.</param>
/// <param name="RowsCombined">Which slice the ratio is measured on (SAFIRE-style: the final, row-combined slice, so one entry serves every slice thickness).</param>
/// <param name="UnitKey">The calibrated unit's M_sys key (<see cref="SystemMtf.KeyText"/>): another unit needs the one-point water check.</param>
/// <param name="Calibration">The calibration settings (phantom, technique, seeds, grid, solver).</param>
/// <param name="FitForm">The fit's form (<see cref="IrStrengthFit"/>).</param>
/// <param name="FitRule">Which grid points the fit uses (the others are kept and marked).</param>
/// <param name="Groups">The shape groups.</param>
/// <param name="Validation">The leave-one-out check of the fit (largest error in noise ratio per group), when generated.</param>
public sealed record IrStrengthProfileTable(IrProfile Profile, IReadOnlyList<double> Targets, string TargetsSource, string RowsCombined, string UnitKey,
    IrCalibrationSettings Calibration, string FitForm, string FitRule, IReadOnlyList<IrStrengthGroup> Groups,
    IReadOnlyList<IrStrengthGroupCheck>? Validation = null)
{
    /// <summary>The group whose shapes include <paramref name="kernel"/>'s family's shape, and that shape's index in it; throws when none does.</summary>
    public (IrStrengthGroup Group, int ShapeIndex) Group(KernelCalibration kernel)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        string shape = kernel.Kernel.Table.Family(kernel.Kernel.Kernel.Family)?.Shape
            ?? throw new ArgumentException($"{kernel.Kernel.Name} has no target shape.", nameof(kernel));
        IrStrengthGroup g = Groups.FirstOrDefault(g => g.Shapes.Contains(shape, StringComparer.Ordinal))
            ?? throw new ArgumentException($"The strength table has no group for the '{shape}' shape ({kernel.Kernel.Name}).", nameof(kernel));
        return (g, g.Shapes.ToList().IndexOf(shape));
    }

    internal void Validate(string what)
    {
        if (Targets.Count != SiemensStyleIrSettings.MaxStrength || Targets.Any(t => !(t > 0 && t < 1)) || Targets.Zip(Targets.Skip(1)).Any(p => !(p.Second < p.First)))
            throw new InvalidDataException($"The {what}'s {Profile} targets must be {SiemensStyleIrSettings.MaxStrength} falling ratios in (0, 1).");
        _ = IrStrengthFit.BasisSize(FitForm, 1);
        if (Groups.Count == 0 || Groups.SelectMany(g => g.Shapes).Distinct(StringComparer.Ordinal).Count() != Groups.Sum(g => g.Shapes.Count))
            throw new InvalidDataException($"The {what}'s {Profile} groups must name each shape once.");
        foreach (IrStrengthGroup g in Groups) g.Validate(what, FitForm);
    }
}

/// <summary>
/// A shape group (e.g. Br/Hr = "regular"): the fit's coefficients per strength, the span of ρ50 × pixel it was fitted on (the fit is
/// clamped to it) and the grid points.
/// </summary>
/// <param name="Group">Group name.</param>
/// <param name="Shapes">The Siemens-style target shapes (<c>siemens-style.json</c>) in the group; each after the first gets its own offset in the fit.</param>
/// <param name="MinRho50TimesPixel">Smallest ρ50 × pixel of the fitted points (cycles/mm × mm).</param>
/// <param name="MaxRho50TimesPixel">Largest ρ50 × pixel of the fitted points.</param>
/// <param name="Coefficients">Per strength S1–S5, the coefficients of ln(κ·Ni) in the fit's basis.</param>
/// <param name="Points">The calibration grid points.</param>
public sealed record IrStrengthGroup(string Group, IReadOnlyList<string> Shapes, double MinRho50TimesPixel, double MaxRho50TimesPixel,
    IReadOnlyList<IReadOnlyList<double>> Coefficients, IReadOnlyList<IrStrengthPoint> Points)
{
    /// <summary>
    /// κ of <paramref name="strength"/> at ρ50 × pixel <paramref name="rho50TimesPixel"/> on pixels of <paramref name="pixelMm"/> for the
    /// group's shape <paramref name="shapeIndex"/>, with <paramref name="imageLoops"/> image loops: exp(fit)/Ni (the fit is of κ·Ni, the
    /// image loops' total step). Outside the fitted span κ is held at the span's edge with the loop rule's Ni there (for
    /// <paramref name="rawLoops"/>): below it the rule adds loops as fast as the needed κ·Ni grows (5.9c: Br32 at ρ50 × pixel 0.10 needed
    /// κ5 0.420 against 0.411 at the edge, 0.116), so holding κ·Ni would under-smooth.
    /// </summary>
    public double Kappa(double rho50TimesPixel, double pixelMm, int shapeIndex, int imageLoops, int strength, string fitForm, int rawLoops)
    {
        if (strength is < SiemensStyleIrSettings.MinStrength or > SiemensStyleIrSettings.MaxStrength)
            throw new ArgumentOutOfRangeException(nameof(strength), strength, "Strength must lie in 1–5.");
        if (imageLoops < 1) throw new ArgumentOutOfRangeException(nameof(imageLoops), imageLoops, "At least one image loop.");
        double x = Math.Clamp(rho50TimesPixel, MinRho50TimesPixel, MaxRho50TimesPixel);
        double[] phi = IrStrengthFit.Basis(fitForm, x, pixelMm, shapeIndex, Shapes.Count);
        double loopShift = x == rho50TimesPixel ? 1.0
            : (double)RuleLoops(rho50TimesPixel, pixelMm, rawLoops) / RuleLoops(x, pixelMm, rawLoops);
        return Math.Exp(IrStrengthFit.Dot(Coefficients[strength - SiemensStyleIrSettings.MinStrength], phi)) / imageLoops * loopShift;
    }

    private static int RuleLoops(double rho50TimesPixel, double pixelMm, int rawLoops) =>
        SiemensStyleIr.ImageLoopsFor(rho50TimesPixel / pixelMm * FbpKernel.MmPerCm, pixelMm, rawLoops);

    internal void Validate(string what, string fitForm)
    {
        int n = IrStrengthFit.BasisSize(fitForm, Shapes.Count);
        if (Coefficients.Count != SiemensStyleIrSettings.MaxStrength || Coefficients.Any(c => c.Count != n || c.Any(v => !double.IsFinite(v))))
            throw new InvalidDataException($"The {what}'s group '{Group}' needs {n} finite coefficients for each of {SiemensStyleIrSettings.MaxStrength} strengths.");
        if (!(MinRho50TimesPixel > 0 && MaxRho50TimesPixel >= MinRho50TimesPixel))
            throw new InvalidDataException($"The {what}'s group '{Group}' has a bad ρ50 × pixel span.");
        foreach (IrStrengthPoint p in Points)
            if (p.Kappa.Count != SiemensStyleIrSettings.MaxStrength || p.Ratio.Count != SiemensStyleIrSettings.MaxStrength || !Shapes.Contains(p.Shape, StringComparer.Ordinal))
                throw new InvalidDataException($"The {what}'s point {p.Kernel} at {p.PixelMm} mm needs a κ and a ratio per strength and one of the group's shapes.");
    }
}

/// <summary>
/// One calibration grid point: the kernel (the group's representative at the nearest whole index), its aim ρ50, the pixel size, the
/// solved κ and the noise ratio reached per strength.
/// </summary>
/// <param name="Kernel">Kernel name, e.g. "Br44".</param>
/// <param name="Shape">Its target shape.</param>
/// <param name="GridRho50LpPerCm">The grid's ρ50 the kernel was picked for.</param>
/// <param name="AimRho50LpPerCm">The kernel's aim ρ50 on the unit (its target, or a limited kernel's reachable one).</param>
/// <param name="PixelMm">Pixel size.</param>
/// <param name="ImageLoops">Ni used.</param>
/// <param name="Kappa">Solved κ per strength.</param>
/// <param name="Ratio">Noise SD over FBP's at that κ (two seeds).</param>
/// <param name="RatioAtZero">Noise SD over FBP's with no prior (the engine's β = 0 identity on this kernel and pixel size).</param>
/// <param name="Excluded">Why the fit leaves the point out (null when it is fitted).</param>
public sealed record IrStrengthPoint(string Kernel, string Shape, double GridRho50LpPerCm, double AimRho50LpPerCm, double PixelMm, int ImageLoops,
    IReadOnlyList<double> Kappa, IReadOnlyList<double> Ratio, double RatioAtZero, string? Excluded = null)
{
    /// <summary>ρ50 × pixel (cycles/mm × mm).</summary>
    [JsonIgnore]
    public double Rho50TimesPixel => IrStrengthFit.Rho50TimesPixel(AimRho50LpPerCm, PixelMm);
}

/// <summary>The fit's leave-one-out check for a group: each fitted point's κ predicted from the others, turned into a noise ratio on that point's own solved curve.</summary>
/// <param name="Group">Group name.</param>
/// <param name="MaxRatioError">Largest |ratio − target| over points and strengths.</param>
/// <param name="RmsRatioError">RMS of the ratio errors.</param>
/// <param name="Checked">Point-strength pairs checked (0 when the group has too few points to leave one out).</param>
/// <param name="Worst">The point and strength with the largest error, e.g. "Br34 0.4 mm S5".</param>
public sealed record IrStrengthGroupCheck(string Group, double MaxRatioError, double RmsRatioError, int Checked, string Worst);
