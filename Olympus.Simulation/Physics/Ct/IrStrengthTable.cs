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
        double rho50 = SiemensStyleIr.EngineRho50LpPerCm(kernel, pixelSpacingMm);
        int ni = imageLoops ?? SiemensStyleIr.ImageLoopsFor(rho50, pixelSpacingMm, p.Calibration.RawLoops);
        if (group.Limited is { } limited && SiemensStyleIr.EngineKernel(kernel, pixelSpacingMm) is PixelLimitedKernel)
            return limited.Kappa(pixelSpacingMm, IrStrengthFit.Rho50TimesPixel(rho50, pixelSpacingMm), IrStrengthFit.Rho50TimesPixel(kernel.AimRho50LpPerCm, pixelSpacingMm),
                shape, group.Shapes.Count, ni, strength);
        // The fit's pixel term is held at the calibrated pixel span (as the limited fit's): a quadratic in ln(pixel) extrapolated to 0.2 mm
        // gave Br40 S3 0.617 (5B review finding 3); outside the span the pipeline adds the water check (CheckNeeded).
        return group.Kappa(IrStrengthFit.Rho50TimesPixel(rho50, pixelSpacingMm), Math.Clamp(pixelSpacingMm, p.MinPixelMm, p.MaxPixelMm), shape, ni, strength,
            p.FitForm, p.Calibration.RawLoops);
    }

    /// <summary>
    /// Why κ from this table needs the one-point water check for <paramref name="kernel"/> on pixels of <paramref name="pixelSpacingMm"/>
    /// with <paramref name="subSlicesPerSlice"/> sub-slices per slice, on the unit the table was made on (<see cref="IrStrengthCheck.None"/>
    /// when the table serves it as calibrated): a pixel outside the calibrated span, a documented known deviation of the kernel and pixel
    /// (<see cref="IsKnownDeviation"/>), or ADMIRE-style with another sub-slice count than the entry's.
    /// </summary>
    public IrStrengthCheck CheckNeeded(IrProfile profile, KernelCalibration kernel, double pixelSpacingMm, int subSlicesPerSlice = 1)
    {
        IrStrengthProfileTable p = Profile(profile);
        IrStrengthCheck check = IrStrengthCheck.None;
        if (pixelSpacingMm < p.MinPixelMm - PixelSlackMm || pixelSpacingMm > p.MaxPixelMm + PixelSlackMm) check |= IrStrengthCheck.PixelSize;
        if (IsKnownDeviation(profile, kernel, pixelSpacingMm)) check |= IrStrengthCheck.KernelAndPixel;
        if (profile == IrProfile.AdmireStyle && subSlicesPerSlice != p.SubSlicesCombined) check |= IrStrengthCheck.SubSlices;
        return check;
    }

    /// <summary>
    /// True when the table documents that its fit misses <paramref name="kernel"/> on pixels of <paramref name="pixelSpacingMm"/>: the
    /// kernel runs unlimited, and the profile's group holds a point of the kernel's shape that the fit left out although the engine ran it
    /// unlimited (SAFIRE-style: the I-kernel's β = 0 identity off by more than 0.01, e.g. Br64 and Br69 at 0.4 mm), at a ρ50 at or below the
    /// kernel's and a pixel at or above this one (sharper kernels on finer pixels are further from the identity). 5B review finding 8: those
    /// pairs were served from a fit they were excluded from (Br64 at 0.4 mm S3 0.639 for 0.67).
    /// </summary>
    public bool IsKnownDeviation(IrProfile profile, KernelCalibration kernel, double pixelSpacingMm)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        if (SiemensStyleIr.EngineKernel(kernel, pixelSpacingMm) is PixelLimitedKernel) return false;
        (IrStrengthGroup group, int shape) = Profile(profile).Group(kernel);
        string shapeName = group.Shapes[shape];
        return group.Points.Any(q => q.Excluded is not null && !q.Limited && string.Equals(q.Shape, shapeName, StringComparison.Ordinal)
            && q.AimRho50LpPerCm <= kernel.AimRho50LpPerCm + Rho50SlackLpPerCm && pixelSpacingMm <= q.PixelMm + PixelSlackMm);
    }

    /// <summary>Tolerance of the pixel comparisons, mm (pixels from a field and matrix are not exact decimals).</summary>
    private const double PixelSlackMm = 1e-6;

    /// <summary>Tolerance of the ρ50 comparison, lp/cm (the table keeps ρ50 rounded to its written digits).</summary>
    private const double Rho50SlackLpPerCm = 1e-3;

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
/// <param name="SubSlicesCombined">
/// Sub-slices averaged into the final slice the ratio is measured on (ADMIRE-style: 4 sub-slices of 1.25 mm into 5 mm; another count
/// gets the water check, <see cref="IrStrengthTable.CheckNeeded"/>); 1 for SAFIRE-style, which runs on the final slice.
/// </param>
public sealed record IrStrengthProfileTable(IrProfile Profile, IReadOnlyList<double> Targets, string TargetsSource, string RowsCombined, string UnitKey,
    IrCalibrationSettings Calibration, string FitForm, string FitRule, IReadOnlyList<IrStrengthGroup> Groups,
    IReadOnlyList<IrStrengthGroupCheck>? Validation = null, int SubSlicesCombined = 1)
{
    /// <summary>The smallest calibrated pixel, mm (the calibration grid's).</summary>
    [JsonIgnore]
    public double MinPixelMm => Calibration.GridPixelMm.Min();

    /// <summary>The largest calibrated pixel, mm.</summary>
    [JsonIgnore]
    public double MaxPixelMm => Calibration.GridPixelMm.Max();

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
/// <param name="Limited">
/// The fit for kernels the engine limits to the pixel Nyquist frequency (<see cref="PixelLimitedKernel"/>, ρ50 × pixel above 0.3): their
/// κ·Ni depends on how much of the kernel's band the taper cuts as well as on the window's ρ50 × pixel (5.9b follow-up), so they get their
/// own (<see cref="IrLimitedFit"/>); null when the grid has none.
/// </param>
public sealed record IrStrengthGroup(string Group, IReadOnlyList<string> Shapes, double MinRho50TimesPixel, double MaxRho50TimesPixel,
    IReadOnlyList<IReadOnlyList<double>> Coefficients, IReadOnlyList<IrStrengthPoint> Points, IrLimitedFit? Limited = null)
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
        Limited?.Validate(what, Group, Shapes.Count);
    }
}

/// <summary>
/// The fit of a group's pixel-limited kernels: ln(κ·Ni) = c0 + c1·v + c2·v² + c3·e + c4·g + c5·g·v (+ one offset per shape after the
/// group's first), v = ln(pixel/0.7 mm), e = ln(x/0.32) with x the limited window's ρ50 × pixel, g = ln(x_aim/0.32) with x_aim the
/// kernel's own aim ρ50 × pixel; each clamped to the limited points' span. With the limit at ρ50 × pixel 0.3 the limited windows' x runs
/// from 0.3 (barely limited, the taper above the kernel's ρ50) to 0.45 (the taper sets the shape), and kernels of the same x differ by how
/// much of their band the taper cuts (their aim): the former pixel-only form (c0 + c1·v) missed held-out points by up to 0.13 in noise
/// ratio, this one by 0.014–0.07 (5.9c after the rebase, SAFIRE-style; the lung shape's points are the least regular).
/// </summary>
/// <param name="MinPixelMm">Smallest pixel of the limited points, mm.</param>
/// <param name="MaxPixelMm">Largest pixel of the limited points, mm.</param>
/// <param name="Coefficients">Per strength S1–S5, the coefficients.</param>
/// <param name="MinRho50TimesPixel">Smallest limited-window ρ50 × pixel of the points.</param>
/// <param name="MaxRho50TimesPixel">Largest limited-window ρ50 × pixel of the points.</param>
/// <param name="MinAimRho50TimesPixel">Smallest aim ρ50 × pixel of the points.</param>
/// <param name="MaxAimRho50TimesPixel">Largest aim ρ50 × pixel of the points.</param>
public sealed record IrLimitedFit(double MinPixelMm, double MaxPixelMm, IReadOnlyList<IReadOnlyList<double>> Coefficients,
    double MinRho50TimesPixel, double MaxRho50TimesPixel, double MinAimRho50TimesPixel, double MaxAimRho50TimesPixel)
{
    /// <summary>Basis functions before the shape offsets (1, v, v², e, g, g·v).</summary>
    public const int BaseSize = 6;

    /// <summary>
    /// The basis at pixel <paramref name="pixelMm"/>, limited-window ρ50 × pixel <paramref name="x"/> and aim ρ50 × pixel
    /// <paramref name="aimX"/> (clamped by the caller) for shape <paramref name="shapeIndex"/> of <paramref name="shapes"/>.
    /// </summary>
    public static double[] Basis(double pixelMm, double x, double aimX, int shapeIndex, int shapes)
    {
        var phi = new double[BaseSize + Math.Max(0, shapes - 1)];
        double v = Math.Log(pixelMm / IrStrengthFit.ReferencePixelMm), g = Math.Log(aimX / IrStrengthFit.ReferenceX);
        phi[0] = 1.0;
        phi[1] = v;
        phi[2] = v * v;
        phi[3] = Math.Log(x / IrStrengthFit.ReferenceX);
        phi[4] = g;
        phi[5] = g * v;
        if (shapeIndex > 0) phi[BaseSize + shapeIndex - 1] = 1.0;
        return phi;
    }

    /// <summary>
    /// κ of <paramref name="strength"/> on pixels of <paramref name="pixelMm"/> for a kernel whose limited window reaches ρ50 × pixel
    /// <paramref name="x"/> and whose aim is <paramref name="aimX"/>, with <paramref name="imageLoops"/> image loops.
    /// </summary>
    public double Kappa(double pixelMm, double x, double aimX, int shapeIndex, int shapes, int imageLoops, int strength)
    {
        if (strength is < SiemensStyleIrSettings.MinStrength or > SiemensStyleIrSettings.MaxStrength)
            throw new ArgumentOutOfRangeException(nameof(strength), strength, "Strength must lie in 1–5.");
        if (imageLoops < 1) throw new ArgumentOutOfRangeException(nameof(imageLoops), imageLoops, "At least one image loop.");
        double[] phi = Basis(Math.Clamp(pixelMm, MinPixelMm, MaxPixelMm), Math.Clamp(x, MinRho50TimesPixel, MaxRho50TimesPixel),
            Math.Clamp(aimX, MinAimRho50TimesPixel, MaxAimRho50TimesPixel), shapeIndex, shapes);
        return Math.Exp(IrStrengthFit.Dot(Coefficients[strength - SiemensStyleIrSettings.MinStrength], phi)) / imageLoops;
    }

    internal void Validate(string what, string group, int shapes)
    {
        int n = BaseSize + Math.Max(0, shapes - 1);
        if (Coefficients.Count != SiemensStyleIrSettings.MaxStrength || Coefficients.Any(c => c.Count != n || c.Any(v => !double.IsFinite(v))) || !(MinPixelMm > 0 && MaxPixelMm >= MinPixelMm)
            || !(MinRho50TimesPixel > 0 && MaxRho50TimesPixel >= MinRho50TimesPixel) || !(MinAimRho50TimesPixel > 0 && MaxAimRho50TimesPixel >= MinAimRho50TimesPixel))
            throw new InvalidDataException($"The {what}'s group '{group}' needs a limited-kernel fit of {n} finite coefficients per strength over pixel, rho50 x pixel and aim spans.");
    }
}

/// <summary>
/// One calibration grid point: the kernel (the group's representative at the nearest whole index), its aim ρ50, the pixel size, the
/// solved κ and the noise ratio reached per strength.
/// </summary>
/// <param name="Kernel">Kernel name, e.g. "Br44".</param>
/// <param name="Shape">Its target shape.</param>
/// <param name="GridRho50LpPerCm">The grid's ρ50 the kernel was picked for.</param>
/// <param name="AimRho50LpPerCm">
/// The ρ50 of the window the engine ran (<see cref="SiemensStyleIr.EngineRho50LpPerCm"/>): the kernel's aim on the unit (its target, or a
/// unit-limited kernel's reachable one), or for a pixel-limited kernel the limited window's.
/// </param>
/// <param name="PixelMm">Pixel size.</param>
/// <param name="ImageLoops">Ni used.</param>
/// <param name="Kappa">Solved κ per strength.</param>
/// <param name="Ratio">Noise SD over FBP's at that κ (two seeds).</param>
/// <param name="RatioAtZero">Noise SD over FBP's with no prior (the engine's β = 0 identity on this kernel and pixel size).</param>
/// <param name="Excluded">Why the fit leaves the point out (null when it is fitted).</param>
/// <param name="Limited">True when the engine ran the kernel limited to the pixel Nyquist frequency (the point enters <see cref="IrStrengthGroup.Limited"/>).</param>
/// <param name="KernelAimRho50LpPerCm">The kernel's own aim ρ50 on the unit before any pixel limit (lp/cm; the limited-kernel fit's aim term); null in a table written before it was kept.</param>
public sealed record IrStrengthPoint(string Kernel, string Shape, double GridRho50LpPerCm, double AimRho50LpPerCm, double PixelMm, int ImageLoops,
    IReadOnlyList<double> Kappa, IReadOnlyList<double> Ratio, double RatioAtZero, string? Excluded = null, bool Limited = false, double? KernelAimRho50LpPerCm = null)
{
    /// <summary>ρ50 × pixel (cycles/mm × mm).</summary>
    [JsonIgnore]
    public double Rho50TimesPixel => IrStrengthFit.Rho50TimesPixel(AimRho50LpPerCm, PixelMm);

    /// <summary>The kernel's aim ρ50 × pixel (its own, before a pixel limit; the window's when the aim was not kept).</summary>
    [JsonIgnore]
    public double AimRho50TimesPixel => IrStrengthFit.Rho50TimesPixel(KernelAimRho50LpPerCm ?? AimRho50LpPerCm, PixelMm);
}

/// <summary>The fit's leave-one-out check for a group: each fitted point's κ predicted from the others, turned into a noise ratio on that point's own solved curve.</summary>
/// <param name="Group">Group name.</param>
/// <param name="MaxRatioError">Largest |ratio − target| over points and strengths.</param>
/// <param name="RmsRatioError">RMS of the ratio errors.</param>
/// <param name="Checked">Point-strength pairs checked (0 when the group has too few points to leave one out).</param>
/// <param name="Worst">The point and strength with the largest error, e.g. "Br34 0.4 mm S5".</param>
public sealed record IrStrengthGroupCheck(string Group, double MaxRatioError, double RmsRatioError, int Checked, string Worst);

/// <summary>Why the strength table's κ needs the one-point water check (<see cref="IrStrengthCalibration.WaterCheck"/>); flags.</summary>
[Flags]
public enum IrStrengthCheck
{
    /// <summary>The table serves the request as calibrated.</summary>
    None = 0,

    /// <summary>The unit is not the one the table was made on (its blur differs).</summary>
    Unit = 1,

    /// <summary>The pixel lies outside the table's calibrated span (0.4–1.0 mm).</summary>
    PixelSize = 2,

    /// <summary>A documented known deviation of the kernel on this pixel size (<see cref="IrStrengthTable.IsKnownDeviation"/>).</summary>
    KernelAndPixel = 4,

    /// <summary>ADMIRE-style with another number of sub-slices per slice than the table's entry (4, i.e. 5 mm slices).</summary>
    SubSlices = 8,
}
