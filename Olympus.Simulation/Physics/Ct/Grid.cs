using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// A focused one-dimensional anti-scatter grid: septa of thickness t (mm) and height h, separated by interspaces of width d, period
/// D = d + t, grid ratio r = h/d. The septa are focused on the source, so a primary photon arrives along them (incidence angle 0). A
/// photon whose direction makes the projected angle θ with the focal direction in the plane across the septa (and ψ along them) moves
/// sideways by s = h·tan θ while it crosses the grid, along a path of h·√(1 + tan²θ + tan²ψ). Its transmission, averaged over the entry
/// position x in one period, is T = (1/D)∫₀ᴰ exp(−μ_s·ℓ_s(x) − μ_i·ℓ_i(x)) dx, where ℓ_s and ℓ_i are its path lengths in septum and
/// interspace material: the transmission model of Day and Dance (Phys. Med. Biol. 28 (1983) 1429), evaluated here by the midpoint rule
/// over <see cref="EntryPoints"/> entry positions instead of in closed form. Without an energy the septa are opaque and the interspace
/// transparent (the geometric limit): T = max(0, d − |s|)/D. Grid covers are not modelled. Units: mm, keV, radians.
/// </summary>
public sealed class AntiScatterGrid
{
    /// <summary>Entry positions per period of the transmission average (midpoint rule).</summary>
    public const int EntryPoints = 512;

    /// <summary>Generic CT lamella thickness, mm. ASSUMED: a typical tungsten anti-scatter collimator value, not a sourced design.</summary>
    public const double GenericCtSeptumMm = 0.1;

    /// <summary>Generic CT lamella height, mm. ASSUMED (typical of 1D CT anti-scatter collimators, not a sourced design).</summary>
    public const double GenericCtHeightMm = 20.0;

    private const double MmPerCm = 10.0;

    private readonly PhantomMaterial _septum;
    private readonly PhantomMaterial? _interspace;

    /// <summary>Creates a grid; <paramref name="interspace"/> null means air (no interspace attenuation).</summary>
    public AntiScatterGrid(string name, double septumThicknessMm, double interspaceWidthMm, double heightMm, PhantomMaterial septum,
        PhantomMaterial? interspace)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(septum);
        if (!(septumThicknessMm >= 0.0) || !(interspaceWidthMm > 0.0) || !(heightMm > 0.0))
            throw new ArgumentOutOfRangeException(nameof(heightMm), "Septum thickness must not be negative; interspace and height must be positive (mm).");
        Name = name;
        SeptumThicknessMm = septumThicknessMm;
        InterspaceWidthMm = interspaceWidthMm;
        HeightMm = heightMm;
        _septum = septum;
        _interspace = interspace;
    }

    /// <summary>
    /// The generic CT unit's grid: tungsten lamellae (<see cref="GenericCtSeptumMm"/> thick, <see cref="GenericCtHeightMm"/> high) in
    /// air, one per detector channel, i.e. a period equal to the channel pitch at the detector (<paramref name="periodMm"/>).
    /// </summary>
    public static AntiScatterGrid GenericCt(double periodMm) =>
        new("generic-ct-tungsten", GenericCtSeptumMm, periodMm - GenericCtSeptumMm, GenericCtHeightMm, FilterMaterials.Tungsten, null);

    /// <summary>A radiographic lead grid of <paramref name="ratio"/> with <paramref name="stripsPerCm"/> strips of <paramref name="septumMm"/>.</summary>
    public static AntiScatterGrid Radiographic(double ratio, double stripsPerCm, double septumMm, PhantomMaterial? interspace)
    {
        if (!(ratio > 0.0) || !(stripsPerCm > 0.0)) throw new ArgumentOutOfRangeException(nameof(ratio), "Ratio and strip frequency must be positive.");
        double d = MmPerCm / stripsPerCm - septumMm;
        return new AntiScatterGrid(FormattableString.Invariant($"radiographic-{ratio:G}to1"), septumMm, d, ratio * d, FilterMaterials.Lead, interspace);
    }

    /// <summary>Grid name.</summary>
    public string Name { get; }

    /// <summary>Septum thickness t, mm.</summary>
    public double SeptumThicknessMm { get; }

    /// <summary>Interspace width d, mm.</summary>
    public double InterspaceWidthMm { get; }

    /// <summary>Septum height h, mm.</summary>
    public double HeightMm { get; }

    /// <summary>Grid ratio h/d.</summary>
    public double Ratio => HeightMm / InterspaceWidthMm;

    /// <summary>Period D = d + t, mm.</summary>
    public double PeriodMm => InterspaceWidthMm + SeptumThicknessMm;

    /// <summary>Open fraction d/D (the primary transmission of the geometric limit).</summary>
    public double OpenFraction => InterspaceWidthMm / PeriodMm;

    /// <summary>A short text of every parameter (for cache keys).</summary>
    public string Description => FormattableString.Invariant(
        $"{Name}:t={SeptumThicknessMm:R}:d={InterspaceWidthMm:R}:h={HeightMm:R}:{_septum.Key}:{_interspace?.Key ?? "air"}");

    /// <summary>Primary transmission (incidence along the septa) at <paramref name="energyKeV"/>; the geometric limit when null.</summary>
    public double PrimaryTransmission(double? energyKeV = null) => ScatterTransmission(0.0, energyKeV);

    /// <summary>
    /// Transmission of a photon at <paramref name="incidenceAngleRad"/> across the septa (and <paramref name="alongSeptaRad"/> along
    /// them) at <paramref name="energyKeV"/>; the geometric limit (opaque septa, clear interspace) when the energy is null.
    /// </summary>
    public double ScatterTransmission(double incidenceAngleRad, double? energyKeV = null, double alongSeptaRad = 0.0)
    {
        double tu = Math.Tan(incidenceAngleRad), tv = Math.Tan(alongSeptaRad);
        if (!double.IsFinite(tu) || !double.IsFinite(tv) || Math.Abs(incidenceAngleRad) >= Math.PI / 2 || Math.Abs(alongSeptaRad) >= Math.PI / 2)
            return 0.0;
        double shift = Math.Abs(HeightMm * tu), d = InterspaceWidthMm, period = PeriodMm;
        if (energyKeV is not { } e) return Math.Max(0.0, d - shift) / period;
        double path = HeightMm * Math.Sqrt(1.0 + tu * tu + tv * tv);
        double muS = MaterialMixing.LinearAttenuationPerCm(_septum, e) / MmPerCm;
        double muI = _interspace is null ? 0.0 : MaterialMixing.LinearAttenuationPerCm(_interspace, e) / MmPerCm;
        double sum = 0.0;
        for (int k = 0; k < EntryPoints; k++)
        {
            double x = (k + 0.5) / EntryPoints * period;
            double septumFraction = shift == 0.0 ? (x >= d ? 1.0 : 0.0) : (SeptumLength(x + shift) - SeptumLength(x)) / shift;
            sum += Math.Exp(-path * (muS * septumFraction + muI * (1.0 - septumFraction)));
        }
        return sum / EntryPoints;
    }

    /// <summary>Length (mm) of septum material in [0, x] across the septa: each period holds interspace [0, d) then septum [d, D).</summary>
    private double SeptumLength(double x)
    {
        double period = PeriodMm, cells = Math.Floor(x / period), rest = x - cells * period;
        return cells * SeptumThicknessMm + Math.Clamp(rest - InterspaceWidthMm, 0.0, SeptumThicknessMm);
    }
}
