using System.Globalization;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>One bar pattern on a real scan: its frequency, the bar–gap amplitude estimated from its fundamental (HU) and whether it is visible.</summary>
public sealed record BarPatternReading(double LpPerCm, double AmplitudeHu, bool Visible);

/// <summary>One wire ramp's suggested count: how many wires look at least half as bright as the brightest, and the width that gives (mm).</summary>
public sealed record WireRampReading(string Ramp, int Wires, double WidthMm);

/// <summary>
/// The measures that differ on a real scan from the simulator's (which know the phantom's exact bar phases and wire positions):
/// <list type="bullet">
/// <item>Limiting resolution, phase-free: each pattern's fundamental at its own frequency, in its best direction, inside a circle that
/// stays clear of the square's edges; a square wave of bar–gap difference D has a fundamental of amplitude 2D/π, so D = π/2 × that.
/// Visible when D ≥ <see cref="BarPatternMeasure.RoseFactor"/> × the pixel noise SD (the simulator's Rose-type rule).</item>
/// <item>Slice width, a suggestion to confirm by eye (ACR 2004 testing instructions §5.9: wires at least 50 % as bright as the central
/// wires, counted per ramp, ÷ 2): each ramp's two staggered wire columns are profiled across the wires and their peaks counted.</item>
/// </list>
/// </summary>
public static class RealScanMeasures
{
    /// <summary>Radius of the circle sampled inside a bar square (its inscribed circle is 7.5 mm), mm.</summary>
    public const double BarCircleRadiusMm = 4.5;

    /// <summary>Direction search for the bar patterns, degrees.</summary>
    public const double DirectionStepDeg = 1.0;

    /// <summary>Sampling step of the real-scan measures, mm.</summary>
    public const double StepMm = 0.2;

    /// <summary>The wire-ramp region: ± this along the wires and across them about the ramp centre, mm.</summary>
    public const double RampHalfLengthMm = 20.0, RampHalfHeightMm = 14.0;

    /// <summary>Each visible wire stands for this much z, mm (the ACR ramps' 0.5 mm increments).</summary>
    public const double MmPerWire = 0.5;

    /// <summary>The bar patterns of <paramref name="slice"/>, lowest frequency first.</summary>
    public static IReadOnlyList<BarPatternReading> BarPatterns(CtImageVolume v, int slice, PhantomDefinition phantom, PhantomPlacement placement, double noiseSdHu)
    {
        var result = new List<BarPatternReading>();
        // above the pixel grid's Nyquist frequency a pattern can only show as an alias: never visible
        double nyquistLpPerCm = 10 / (2 * v.PixelSpacingMm);
        foreach (var p in BarPatternMeasure.Locate(phantom, placement))
        {
            double fundamental = p.LpPerCm < nyquistLpPerCm ? Fundamental(v, slice, p.CentreXMm, p.CentreYMm, p.LpPerCm) : 0;
            double amplitude = Math.PI / 2 * fundamental;
            result.Add(new BarPatternReading(p.LpPerCm, amplitude, p.LpPerCm < nyquistLpPerCm && amplitude >= BarPatternMeasure.RoseFactor * noiseSdHu));
        }
        return result;
    }

    /// <summary>The highest frequency below which every pattern is visible, lp/cm (0 if none).</summary>
    public static double Limiting(IEnumerable<BarPatternReading> readings)
    {
        double limit = 0;
        foreach (var r in readings.OrderBy(r => r.LpPerCm))
        {
            if (!r.Visible) break;
            limit = r.LpPerCm;
        }
        return limit;
    }

    /// <summary>The amplitude of the pattern's fundamental (Hann-weighted circle, best direction), HU.</summary>
    internal static double Fundamental(CtImageVolume v, int slice, double cx, double cy, double lpPerCm)
    {
        var u = new List<double>();
        var w = new List<double>();
        var value = new List<double>();
        for (double x = -BarCircleRadiusMm; x <= BarCircleRadiusMm; x += StepMm)
            for (double y = -BarCircleRadiusMm; y <= BarCircleRadiusMm; y += StepMm)
            {
                double r = Math.Sqrt(x * x + y * y);
                if (r >= BarCircleRadiusMm) continue;
                double s = SliceGeometry.Sample(v, slice, cx + x, cy + y);
                if (double.IsNaN(s)) return 0;
                u.Add(x);
                w.Add(y);
                value.Add(s);
            }
        int n = u.Count;
        var weight = new double[n];
        double sumW = 0, mean = 0;
        for (int i = 0; i < n; i++)
        {
            weight[i] = 0.5 * (1 + Math.Cos(Math.PI * Math.Sqrt(u[i] * u[i] + w[i] * w[i]) / BarCircleRadiusMm));
            sumW += weight[i];
            mean += weight[i] * value[i];
        }
        mean /= sumW;
        double k = 2 * Math.PI * lpPerCm / 10, best = 0;
        for (double deg = 0; deg < 180; deg += DirectionStepDeg)
        {
            double c = Math.Cos(deg * Math.PI / 180), sn = Math.Sin(deg * Math.PI / 180), re = 0, im = 0;
            for (int i = 0; i < n; i++)
            {
                double phase = k * (u[i] * c + w[i] * sn), d = weight[i] * (value[i] - mean);
                re += d * Math.Cos(phase);
                im += d * Math.Sin(phase);
            }
            best = Math.Max(best, 2 * Math.Sqrt(re * re + im * im) / sumW);
        }
        return best;
    }

    /// <summary>The suggested wire count of the top (12 o'clock) and bottom (6 o'clock) ramps on <paramref name="slice"/>.</summary>
    public static IReadOnlyList<WireRampReading> WireRamps(CtImageVolume v, int slice, PhantomPlacement placement)
    {
        var toScanner = placement.ToTransform();
        Vec3 along = toScanner.TransformVector(new Vec3(1, 0, 0)), across = toScanner.TransformVector(new Vec3(0, 1, 0));
        var readings = new List<WireRampReading>();
        foreach ((string name, double y) in new[] { ("Top", AcrCt464.InsertOffsetMm), ("Bottom", -AcrCt464.InsertOffsetMm) })
        {
            Vec3 centre = toScanner.TransformPoint(new Vec3(0, y, 0));
            int nu = (int)Math.Round(2 * RampHalfLengthMm / StepMm) + 1, nv = (int)Math.Round(2 * RampHalfHeightMm / StepMm) + 1;
            var grid = new double[nv, nu];
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    double a = -RampHalfLengthMm + i * StepMm, b = -RampHalfHeightMm + j * StepMm;
                    double s = SliceGeometry.Sample(v, slice, centre.X + a * along.X + b * across.X, centre.Y + a * along.Y + b * across.Y);
                    grid[j, i] = double.IsNaN(s) ? 0 : s;
                }
            // the wire columns: where the mean along the ramp's height stands out from the background
            var column = Enumerable.Range(0, nu).Select(i => Enumerable.Range(0, nv).Average(j => grid[j, i])).ToArray();
            double bg = Median(column), peak = column.Max();
            var wire = Enumerable.Range(0, nu).Where(i => column[i] > bg + 0.25 * (peak - bg)).ToList();
            int count = 0;
            if (wire.Count > 0 && peak > bg)
            {
                int mid = (wire[0] + wire[^1]) / 2;
                count = Peaks(grid, wire[0], mid, nv) + Peaks(grid, mid, wire[^1] + 1, nv);
            }
            readings.Add(new WireRampReading(name, count, count * MmPerWire));
        }
        return readings;
    }

    /// <summary>The profile across the wires of columns [from, to): its peaks at least half as high (above the median) as the mean of the three highest.</summary>
    private static int Peaks(double[,] grid, int from, int to, int nv)
    {
        if (to <= from) return 0;
        var profile = Enumerable.Range(0, nv).Select(j => Enumerable.Range(from, to - from).Average(i => grid[j, i])).ToArray();
        double bg = Median(profile);
        var heights = new List<double>();
        for (int j = 1; j < nv - 1; j++)
            if (profile[j] >= profile[j - 1] && profile[j] > profile[j + 1] && profile[j] > bg) heights.Add(profile[j] - bg);
        if (heights.Count == 0) return 0;
        double top = heights.OrderDescending().Take(3).Average();
        return heights.Count(h => h >= 0.5 * top);
    }

    private static double Median(double[] values)
    {
        var sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    /// <summary>"4 lp/cm 621 · 5 lp/cm 296 · …".</summary>
    public static string BarDetail(IReadOnlyList<BarPatternReading> readings, double noiseSdHu) =>
        string.Join(" · ", readings.Select(r => string.Create(CultureInfo.CurrentCulture, $"{r.LpPerCm:0} lp/cm {r.AmplitudeHu:0}")))
        + string.Create(CultureInfo.CurrentCulture, $" HU bar–gap; visible at ≥ {BarPatternMeasure.RoseFactor:0} × noise SD {noiseSdHu:0.0} HU");
}
