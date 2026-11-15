using System.Globalization;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.1b (explicit): the grid model against IAEA Diagnostic Radiology Physics (2014) Table 6.3 (LucAl phantoms, 25.4 cm field;
/// digest C): SPR behind the grid = SPR₀·T_s/T_p and Bucky factor = (1 + SPR₀)/(T_p + T_s·SPR₀) for 6:1 to 16:1. Grid construction:
/// the 40 cm⁻¹ grid of IAEA Table 6.2 (lead strips 0.050 mm, interspace 0.20 mm) with the height set by the ratio and a PMMA
/// interspace (stand-in for "plastic, carbon fibre or other low atomic number material"). The table does not give the grids it used nor
/// the scatter's angles, so two things are assumed: single effective energies (primary / scatter: 48 / 42 keV for the 70 kV abdomen,
/// 65 / 55 keV for the 120 kV chest) and a scatter radiance ∝ cosⁿθ at the grid whose exponent n is fitted per phantom (one number
/// against the ten published values). Acceptance: the abdomen within 10 % (SPR and Bucky factor at every ratio). The chest is reported
/// only: its T_p = CIF/Bucky of 0.82–0.87 exceeds this grid's 0.80 open fraction, i.e. the table's chest grids were built differently.
/// Report: %TEMP%/olympus-grid-report.txt.
/// </summary>
public class GridPhysicsTests
{
    private const double StripsPerCm = 40.0, SeptumMm = 0.050;
    private const int ThetaSteps = 48, PhiSteps = 16;
    private const int MaxExponent = 40;
    private const double Tolerance = 0.10;

    private sealed record Phantom(string Name, double Spr0, double PrimaryKeV, double ScatterKeV, (double Ratio, double Spr, double Bucky)[] Rows);

    private static readonly Phantom Abdomen = new("abdomen (soft tissue), 70 kV", 2.472, 48, 42,
        [(6, 0.588, 2.79), (8, 0.433, 3.20), (10, 0.345, 3.53), (12, 0.283, 3.81), (16, 0.211, 4.27)]);

    private static readonly Phantom Chest = new("chest, 120 kV", 0.640, 65, 55,
        [(6, 0.231, 1.53), (8, 0.176, 1.62), (10, 0.141, 1.69), (12, 0.115, 1.75), (16, 0.082, 1.85)]);

    /// <summary>T(θ, φ) on the quadrature grid (θ = (π/2)·s², s midpoints) and its weights for exponent n.</summary>
    private static double[,] TransmissionTable(AntiScatterGrid g, double keV)
    {
        var t = new double[ThetaSteps, PhiSteps];
        for (int i = 0; i < ThetaSteps; i++)
            for (int j = 0; j < PhiSteps; j++)
            {
                double theta = Theta(i), phi = (j + 0.5) / PhiSteps * Math.PI / 2;
                double across = Math.Atan(Math.Tan(theta) * Math.Cos(phi)), along = Math.Atan(Math.Tan(theta) * Math.Sin(phi));
                t[i, j] = g.ScatterTransmission(across, keV, along);
            }
        return t;
    }

    private static double Theta(int i) { double s = (i + 0.5) / ThetaSteps; return Math.PI / 2 * s * s * 0.999; }

    /// <summary>T_s for a radiance ∝ cosⁿθ: ∫ T cosⁿθ·cosθ dΩ / ∫ cosⁿθ·cosθ dΩ (the planar fluence weights cos θ).</summary>
    private static double ScatterTransmission(double[,] t, int n)
    {
        double num = 0.0, den = 0.0;
        for (int i = 0; i < ThetaSteps; i++)
        {
            double theta = Theta(i), s = (i + 0.5) / ThetaSteps;
            double w = Math.Pow(Math.Cos(theta), n + 1) * Math.Sin(theta) * s; // dθ ∝ s ds
            for (int j = 0; j < PhiSteps; j++) { num += w * t[i, j]; den += w; }
        }
        return num / den;
    }

    private static (int N, double Worst, List<string> Lines) Fit(Phantom p)
    {
        var grids = p.Rows.Select(r => AntiScatterGrid.Radiographic(r.Ratio, StripsPerCm, SeptumMm, BuiltInMaterials.Pmma)).ToArray();
        double[] tp = grids.Select(g => g.PrimaryTransmission(p.PrimaryKeV)).ToArray();
        double[][,] tables = grids.Select(g => TransmissionTable(g, p.ScatterKeV)).ToArray();
        (int N, double Worst) best = (0, double.MaxValue);
        for (int n = 0; n <= MaxExponent; n++)
        {
            double worst = 0.0;
            for (int k = 0; k < grids.Length; k++)
            {
                double ts = ScatterTransmission(tables[k], n), spr = p.Spr0 * ts / tp[k], bucky = (1 + p.Spr0) / (tp[k] + ts * p.Spr0);
                worst = Math.Max(worst, Math.Max(Math.Abs(spr / p.Rows[k].Spr - 1), Math.Abs(bucky / p.Rows[k].Bucky - 1)));
            }
            if (worst < best.Worst) best = (n, worst);
        }
        CultureInfo c = CultureInfo.InvariantCulture;
        var lines = new List<string> { string.Create(c, $"{p.Name}: SPR0 {p.Spr0}, fitted radiance exponent n = {best.N}, worst error {100 * best.Worst:F1} %") };
        for (int k = 0; k < grids.Length; k++)
        {
            double ts = ScatterTransmission(tables[k], best.N), spr = p.Spr0 * ts / tp[k], bucky = (1 + p.Spr0) / (tp[k] + ts * p.Spr0);
            lines.Add(string.Create(c, $"  {p.Rows[k].Ratio}:1 Tp {tp[k]:F3} Ts {ts:F3}: SPR {spr:F3} (IAEA {p.Rows[k].Spr}, {100 * (spr / p.Rows[k].Spr - 1):+0;-0} %), Bucky {bucky:F2} (IAEA {p.Rows[k].Bucky}, {100 * (bucky / p.Rows[k].Bucky - 1):+0;-0} %)"));
        }
        return (best.N, best.Worst, lines);
    }

    [Fact(Explicit = true)]
    public void Grid_reproduces_the_iaea_table_6_3_spr_and_bucky_trend_for_the_abdomen()
    {
        var abdomen = Fit(Abdomen);
        var chest = Fit(Chest);
        var lines = abdomen.Lines.Concat(chest.Lines).Append("(chest informational: see the class summary)").ToList();
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-grid-report.txt"), lines);
        Assert.True(abdomen.Worst <= Tolerance, string.Join(Environment.NewLine, lines));
    }
}
