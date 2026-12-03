using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// A focused linear anti-scatter grid on the panel: lead strips of <see cref="StripMm"/> every <see cref="PeriodMm"/>, <see cref="HeightMm"/>
/// tall (ratio × interspace), aluminium interspace, strips running along the panel's V axis and tilted along U so that each points at the
/// focal line <see cref="FocusMm"/> above the panel centre. A ray crossing the grid with lateral drift d = h·tan Δ relative to the
/// local strip direction (Δ in the U–normal plane) is attenuated by the lead and aluminium it actually crosses, averaged over where it
/// enters within one period; the grid is assumed to move during the exposure (a reciprocating bucky), so no grid lines are drawn.
/// The grid's covers are not modelled.
/// </summary>
public sealed class FocusedLinearGrid
{
    private const int EntrySamples = 256;

    /// <summary>A grid of <paramref name="ratio"/>, <paramref name="linesPerCm"/>, <paramref name="stripMm"/> lead and <paramref name="focusMm"/> focus.</summary>
    public FocusedLinearGrid(double ratio, double linesPerCm, double stripMm, double focusMm)
    {
        if (!(ratio > 0) || !(linesPerCm > 0) || !(stripMm > 0) || !(focusMm > 0)) throw new ArgumentOutOfRangeException(nameof(ratio), "Grid parameters must be positive.");
        PeriodMm = 10.0 / linesPerCm;
        if (!(stripMm < PeriodMm)) throw new ArgumentOutOfRangeException(nameof(stripMm), stripMm, "The strip must be thinner than the period.");
        Ratio = ratio;
        StripMm = stripMm;
        FocusMm = focusMm;
        InterspaceMm = PeriodMm - stripMm;
        HeightMm = ratio * InterspaceMm;
    }

    /// <summary>The table grid of <see cref="DxReference"/> (12:1, 40 lines/cm, 110 cm focus, 50 µm lead proxy).</summary>
    public static FocusedLinearGrid TableGrid { get; } = new(DxReference.TableGridRatio.Value, DxReference.TableGridLinesPerCm.Value,
        DxReference.TableGridStripMm.Value, DxReference.TableGridFocusMm.Value);

    public double Ratio { get; }
    public double PeriodMm { get; }
    public double StripMm { get; }
    public double InterspaceMm { get; }
    public double HeightMm { get; }
    public double FocusMm { get; }

    /// <summary>
    /// Transmission at <paramref name="keV"/> of a ray whose direction deviates from the local strip direction by tan Δ =
    /// <paramref name="tanDelta"/> (in the plane across the strips).
    /// </summary>
    public double Transmission(double tanDelta, double keV)
    {
        double muPb = MaterialMixing.LinearAttenuationPerCm(FilterMaterials.Lead, keV) / 10.0;
        double muAl = MaterialMixing.LinearAttenuationPerCm(FilterMaterials.Aluminium, keV) / 10.0;
        if (!double.IsFinite(tanDelta)) return 0.0;
        double h = HeightMm, d = Math.Abs(tanDelta) * h;
        if (d < 1e-9) // straight down a strip direction: the open fraction passes the interspace, the rest crosses the full strip height
            return (InterspaceMm * Math.Exp(-muAl * h) + StripMm * Math.Exp(-muPb * h)) / PeriodMm;
        double pathPerLateral = Math.Sqrt(h * h + d * d) / d;
        double sum = 0.0;
        for (int s = 0; s < EntrySamples; s++)
        {
            double u = (s + 0.5) / EntrySamples * PeriodMm;
            double lead = LeadOverlap(u, u + d);
            sum += Math.Exp(-pathPerLateral * (muPb * lead + muAl * (d - lead)));
        }
        return sum / EntrySamples;
    }

    /// <summary>
    /// <see cref="Transmission"/> at <paramref name="keV"/> tabulated over tan Δ ∈ [−<paramref name="maxTan"/>, <paramref name="maxTan"/>]
    /// (<paramref name="points"/> points, linear interpolation; beyond the range the end value): for the many calls of an exposure.
    /// </summary>
    public Func<double, double> Tabulated(double keV, double maxTan = 1.0, int points = 4001)
    {
        double[] t = TransmissionTable(keV, maxTan, points);
        return tanDelta => Interpolate(t, maxTan, tanDelta);
    }

    /// <summary><see cref="Transmission"/> at <paramref name="keV"/> on <paramref name="points"/> equal steps of tan Δ from −<paramref name="maxTan"/> to <paramref name="maxTan"/>.</summary>
    public double[] TransmissionTable(double keV, double maxTan = 1.0, int points = 4001)
    {
        if (points < 2 || !(maxTan > 0)) throw new ArgumentOutOfRangeException(nameof(points), "A table needs two or more points over a positive range.");
        var t = new double[points];
        double step = 2 * maxTan / (points - 1);
        Parallel.For(0, points, i => t[i] = Transmission(-maxTan + i * step, keV));
        return t;
    }

    /// <summary>
    /// <paramref name="table"/> (<see cref="TransmissionTable"/> over ±<paramref name="maxTan"/>) at <paramref name="tanDelta"/>: linear
    /// interpolation, the end value beyond the range, 0 for a ray that does not cross the grid (tan Δ not finite).
    /// </summary>
    public static double Interpolate(IReadOnlyList<double> table, double maxTan, double tanDelta)
    {
        if (!double.IsFinite(tanDelta)) return 0.0;
        int points = table.Count;
        double step = 2 * maxTan / (points - 1);
        double x = (Math.Clamp(tanDelta, -maxTan, maxTan) + maxTan) / step;
        int i = Math.Min((int)x, points - 2);
        return table[i] + (x - i) * (table[i + 1] - table[i]);
    }

    /// <summary>Lateral length of [a, b] inside the strips (each strip occupies [D, P) of its period, D the interspace).</summary>
    private double LeadOverlap(double a, double b)
    {
        double p = PeriodMm, dI = InterspaceMm;
        double Cumulative(double x) // lead length in [0, x]
        {
            double n = Math.Floor(x / p), r = x - n * p;
            return n * StripMm + Math.Max(0.0, r - dI);
        }
        return Cumulative(b) - Cumulative(a);
    }

    /// <summary>
    /// tan Δ of a photon travelling along unit <paramref name="direction"/> reaching the panel at lateral offset <paramref name="uMm"/>
    /// from the grid's centre line, for a panel with column axis <paramref name="u"/> and normal <paramref name="normal"/> (pointing away
    /// from the source).
    /// </summary>
    public double TanDelta(Vec3 direction, double uMm, Vec3 u, Vec3 normal)
    {
        double along = direction.Dot(normal);
        if (!(along > 0)) return double.PositiveInfinity;
        return direction.Dot(u) / along - uMm / FocusMm;
    }
}
