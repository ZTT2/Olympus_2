using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// Two effects of a real X-ray tube on a radiograph (D250), off unless asked for (<see cref="Pipeline.RadiographRequest.TubeEffects"/>):
/// <list type="bullet">
/// <item>The anode heel effect: along the anode-cathode axis a ray leaves the target at the anode angle plus its own angle from the central
/// ray, so it crosses more or less tungsten. Each panel row's spectrum is the tabulated tungsten spectrum (SpekPy 2.5.4,
/// <see cref="TungstenSpectra"/>) at that take-off angle over the central ray's: weaker and harder toward the anode. The tables run from 7°
/// to 16°; beyond them each energy's fluence follows the target's self-filtration, ln N = A − B / sin θ, fitted to the two nearest tables. The anode is toward the
/// patient's head (<see cref="AnodeTowardHead"/>).</item>
/// <item>Focal-spot blur: a focal spot <c>f</c> mm across draws an object at depth with a penumbra f·OID/SOD at the panel; the primary
/// image is blurred by a box that wide for the patient's middle plane (one plane: a depth-dependent blur would need the depth of every
/// chord).</item>
/// </list>
/// The Monte Carlo scatter keeps the central ray's spectrum and a point source: both effects are small next to its own spread.
/// </summary>
public static class TubeEffects
{
    /// <summary>
    /// The anode lies toward the patient's head on every view (a choice: the usual teaching puts the cathode, the stronger side, over the
    /// thicker end of the part, the abdomen below a chest).
    /// </summary>
    public const bool AnodeTowardHead = true;

    /// <summary>Smallest take-off angle used, degrees (a ray grazing the target face carries nothing; the tables stop at 7°).</summary>
    public const double MinTakeOffDeg = 1.0;

    /// <summary>
    /// The heel factor of each panel row and energy group: fluence at the row's take-off angle over the central ray's, per group energy
    /// <paramref name="groupKeV"/> (index [row · groups + group]).
    /// </summary>
    public static double[] HeelTable(ProjectionGeometry g, double kvp, double anodeAngleDeg, IReadOnlyList<double> groupKeV)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(groupKeV);
        double sid = g.SourceToImageMm;
        double[] central = Fluence(kvp, anodeAngleDeg, groupKeV);
        var table = new double[g.Rows * groupKeV.Count];
        // rows run along V = (0, 0, −1): toward the feet, the cathode side, where the take-off angle grows
        var cache = new Dictionary<int, double[]>();
        for (int r = 0; r < g.Rows; r++)
        {
            double along = (r - (g.Rows - 1) / 2.0) * g.PitchMm * (AnodeTowardHead ? 1 : -1);
            double angle = anodeAngleDeg + Math.Atan2(along, sid) * 180 / Math.PI;
            int key = (int)Math.Round(angle * 20); // 0.05° steps
            if (!cache.TryGetValue(key, out double[]? f)) cache[key] = f = Fluence(kvp, Math.Max(MinTakeOffDeg, key / 20.0), groupKeV);
            for (int k = 0; k < groupKeV.Count; k++) table[r * groupKeV.Count + k] = central[k] > 0 ? f[k] / central[k] : 0;
        }
        return table;
    }

    /// <summary>The unfiltered tungsten fluence at <paramref name="takeOffDeg"/>, per energy, carried on in log beyond the tables.</summary>
    internal static double[] Fluence(double kvp, double takeOffDeg, IReadOnlyList<double> energiesKeV)
    {
        IReadOnlyList<int> a = TungstenSpectra.AnodeAnglesDeg;
        double lo = a[0], hi = a[^1];
        if (takeOffDeg >= lo && takeOffDeg <= hi) return At(TubeBeam.Unfiltered(kvp, takeOffDeg), energiesKeV);
        // Self-filtration in the target: ln N = A − B / sin θ (the path out of the target grows as 1 / sin of the take-off angle), fitted
        // per energy to the two end tables on that side; B is kept ≥ 0, so a smaller angle never gives more.
        (double a0, double a1) = takeOffDeg < lo ? (a[0], a[1]) : (a[^2], a[^1]);
        double[] f0 = At(TubeBeam.Unfiltered(kvp, a0), energiesKeV), f1 = At(TubeBeam.Unfiltered(kvp, a1), energiesKeV);
        double s0 = 1 / Math.Sin(a0 * Math.PI / 180), s1 = 1 / Math.Sin(a1 * Math.PI / 180), s = 1 / Math.Sin(takeOffDeg * Math.PI / 180);
        var f = new double[energiesKeV.Count];
        for (int k = 0; k < f.Length; k++)
        {
            if (f0[k] <= 0 || f1[k] <= 0) { f[k] = takeOffDeg < lo ? 0 : f1[k]; continue; }
            double b = Math.Max(0, (Math.Log(f1[k]) - Math.Log(f0[k])) / (s0 - s1));
            double near = takeOffDeg < lo ? s0 : s1, at = takeOffDeg < lo ? f0[k] : f1[k];
            f[k] = at * Math.Exp(-b * (s - near));
        }
        return f;
    }

    // The spectrum's fluence at each energy, linear between its 1 keV bins.
    private static double[] At(XraySpectrum s, IReadOnlyList<double> energiesKeV)
    {
        var f = new double[energiesKeV.Count];
        for (int k = 0; k < f.Length; k++)
        {
            double e = energiesKeV[k];
            int i = 0;
            while (i + 1 < s.EnergiesKeV.Count && s.EnergiesKeV[i + 1] < e) i++;
            if (i + 1 >= s.EnergiesKeV.Count) { f[k] = s.Fluence[^1]; continue; }
            double e0 = s.EnergiesKeV[i], e1 = s.EnergiesKeV[i + 1], w = e1 > e0 ? Math.Clamp((e - e0) / (e1 - e0), 0, 1) : 0;
            f[k] = s.Fluence[i] * (1 - w) + s.Fluence[i + 1] * w;
        }
        return f;
    }

    /// <summary>
    /// The focal-spot penumbra at the panel, mm, for a focal spot <paramref name="focalSpotMm"/> across and a plane
    /// <paramref name="sourceToPlaneMm"/> from the source in a beam <paramref name="sidMm"/> long: f·(SID − SOD)/SOD.
    /// </summary>
    public static double PenumbraMm(double focalSpotMm, double sourceToPlaneMm, double sidMm) =>
        sourceToPlaneMm <= 0 ? 0 : focalSpotMm * Math.Max(0, sidMm - sourceToPlaneMm) / sourceToPlaneMm;

    /// <summary>
    /// <paramref name="image"/> (columns × rows) blurred in place by a box <paramref name="widthPixels"/> wide both ways (separable; a
    /// fractional width weighs its edge pixels by the fraction). Nothing below a twentieth of a pixel.
    /// </summary>
    public static void BoxBlur(float[] image, int columns, int rows, double widthPixels)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (widthPixels < 0.05) return;
        double half = widthPixels / 2;
        int reach = (int)Math.Ceiling(half - 0.5 + 1e-9);
        var weights = new double[2 * reach + 1];
        for (int d = -reach; d <= reach; d++)
            weights[d + reach] = Math.Clamp(Math.Min(d + 0.5, half) - Math.Max(d - 0.5, -half), 0, 1);
        double sum = weights.Sum();
        for (int i = 0; i < weights.Length; i++) weights[i] /= sum;
        var tmp = new float[image.Length];
        Parallel.For(0, rows, r =>
        {
            for (int c = 0; c < columns; c++)
            {
                double v = 0;
                for (int d = -reach; d <= reach; d++) v += weights[d + reach] * image[r * columns + Math.Clamp(c + d, 0, columns - 1)];
                tmp[r * columns + c] = (float)v;
            }
        });
        Parallel.For(0, columns, c =>
        {
            for (int r = 0; r < rows; r++)
            {
                double v = 0;
                for (int d = -reach; d <= reach; d++) v += weights[d + reach] * tmp[Math.Clamp(r + d, 0, rows - 1) * columns + c];
                image[r * columns + c] = (float)v;
            }
        });
    }
}
