using System.Globalization;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Phantoms.Generators;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Truth;

/// <summary>Where one bar pattern lies in the scanner frame: its frequency (lp/cm), its centre (mm) and the unit direction across its bars.</summary>
public sealed record BarPatternLocation(double LpPerCm, double CentreXMm, double CentreYMm, double DirX, double DirY);

/// <summary>One bar pattern's measurement: bar–gap amplitude (HU), the profile's dominant frequency (lp/cm), the noise SD it is judged against and the verdict.</summary>
public sealed record BarVisibility(double LpPerCm, double AmplitudeHu, double MeasuredLpPerCm, double NoiseSdHu)
{
    /// <summary>The profile's dominant frequency differs from the pattern's own by more than <see cref="BarPatternMeasure.AliasToleranceLpPerCm"/>.</summary>
    public bool Aliased => Math.Abs(MeasuredLpPerCm - LpPerCm) > BarPatternMeasure.AliasToleranceLpPerCm;

    /// <summary>Rose-type visibility: amplitude ≥ <see cref="BarPatternMeasure.RoseFactor"/> × the noise SD, and not aliased.</summary>
    public bool Visible => AmplitudeHu >= BarPatternMeasure.RoseFactor * NoiseSdHu && !Aliased;
}

/// <summary>
/// Limiting high-contrast resolution from the ACR module-4 bar patterns by the Rose-type criterion of Phase 5 (step 5.x validation):
/// a pattern is visible when its bar–gap amplitude, averaged along the bars, is at least <see cref="RoseFactor"/> × the pixel noise SD
/// of a uniform region of the same image and its profile is not aliased. The limiting resolution is the highest frequency below which
/// every pattern is visible.
/// </summary>
public static class BarPatternMeasure
{
    /// <summary>
    /// Rose-type visibility factor: the Rose criterion asks for a signal of about 3–5 noise SD; 3 is used because the noise is the
    /// single-pixel SD while the amplitude is averaged along the bars (Phase 5).
    /// </summary>
    public const double RoseFactor = 3.0;

    /// <summary>A pattern is aliased when the dominant frequency of its profile differs from its own by more than this, lp/cm (half the 1 lp/cm step between neighbouring patterns).</summary>
    public const double AliasToleranceLpPerCm = 0.5;

    /// <summary>Frequency scan of the alias check: 1 to 20 lp/cm in steps of 0.02 lp/cm.</summary>
    private const double ScanFromLpPerCm = 1.0, ScanToLpPerCm = 20.0, ScanStepLpPerCm = 0.02;

    /// <summary>Half-width of the bar and gap samples around their centres, as a fraction of the bar width (the central half of each).</summary>
    private const double BarSampleHalfFraction = 0.25;

    /// <summary>The profile: ±6 mm across the bars, averaged over ±3 mm along them, sampled every 0.02 mm.</summary>
    private const double BarHalfWindowMm = 6.0, BarHalfHeightMm = 3.0, BarStepMm = 0.02;

    private const double MmPerCm = 10.0;
    private const string BarRegionPrefix = "m4/bars-", BarRegionSuffix = "lpcm", SingleBarMarker = "-bar-";

    /// <summary>The bar patterns of an ACR-style phantom (regions "m4/bars-&lt;f&gt;lpcm"), lowest frequency first, in the scanner frame of <paramref name="placement"/>.</summary>
    public static IReadOnlyList<BarPatternLocation> Locate(PhantomDefinition phantom, PhantomPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(placement);
        Transform3 toScanner = placement.ToTransform();
        return phantom.AllRegions
            .Where(r => r.Id.StartsWith(BarRegionPrefix, StringComparison.Ordinal) && !r.Id.Contains(SingleBarMarker, StringComparison.Ordinal)
                        && r.Id.EndsWith(BarRegionSuffix, StringComparison.Ordinal) && r.Solid.Transform is not null)
            .Select(r =>
            {
                TransformSpec t = r.Solid.Transform!;
                double f = double.Parse(r.Id[BarRegionPrefix.Length..^BarRegionSuffix.Length], CultureInfo.InvariantCulture);
                double turn = t.RotationDeg * TransformSpec.DegToRad;
                Vec3 centre = toScanner.TransformPoint(t.TranslationMm);
                Vec3 dir = toScanner.TransformVector(new Vec3(Math.Cos(turn), Math.Sin(turn), 0));
                return new BarPatternLocation(f, centre.X, centre.Y, dir.X, dir.Y);
            }).OrderBy(p => p.LpPerCm).ToList();
    }

    /// <summary>
    /// Per bar pattern of <paramref name="slice"/>: the profile across the bars, the bar–gap amplitude (mean over the central half of
    /// each bar minus the mean over the central half of each gap, bar i centred at (i − (n − 1)/2)·2w) and the profile's dominant
    /// frequency; <paramref name="noiseSdHu"/> is the pixel noise SD of a uniform region of the same image.
    /// </summary>
    public static IReadOnlyList<BarVisibility> Measure(CtImageVolume volume, int slice, IReadOnlyList<BarPatternLocation> patterns, double noiseSdHu,
        double squareMm = AcrCt464.BarSquareMm)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(patterns);
        var result = new List<BarVisibility>();
        int n = (int)Math.Round(2 * BarHalfWindowMm / BarStepMm) + 1, across = (int)Math.Round(2 * BarHalfHeightMm / BarStepMm) + 1;
        foreach (BarPatternLocation p in patterns)
        {
            var profile = new double[n];
            for (int k = 0; k < n; k++)
            {
                double u = -BarHalfWindowMm + k * BarStepMm, sum = 0;
                for (int l = 0; l < across; l++)
                {
                    double w = -BarHalfHeightMm + l * BarStepMm;
                    sum += CtImageMeasure.Sample(volume, slice, p.CentreXMm + u * p.DirX - w * p.DirY, p.CentreYMm + u * p.DirY + w * p.DirX);
                }
                profile[k] = sum / across;
            }
            double width = BarPatternGenerator.BarWidthMm(p.LpPerCm);
            int bars = BarPatternGenerator.BarsPerSquare(p.LpPerCm, squareMm);
            var bar = new List<double>();
            var gap = new List<double>();
            for (int k = 0; k < n; k++)
            {
                double u = -BarHalfWindowMm + k * BarStepMm, x = u / (2 * width) + (bars - 1) / 2.0; // bar i centred at x = i, gap at i + ½
                double nearest = Math.Round(x * 2) / 2;
                if (Math.Abs(x - nearest) * 2 * width > BarSampleHalfFraction * width || nearest < 0 || nearest > bars - 1) continue;
                (nearest == Math.Floor(nearest) ? bar : gap).Add(profile[k]);
            }
            double amplitude = bar.Count == 0 || gap.Count == 0 ? double.NaN : bar.Average() - gap.Average();
            result.Add(new BarVisibility(p.LpPerCm, amplitude, DominantLpPerCm(profile), noiseSdHu));
        }
        return result;
    }

    /// <summary>Limiting resolution: the highest frequency below which every pattern is visible, lp/cm (0 if none).</summary>
    public static double Limiting(IEnumerable<BarVisibility> bars)
    {
        ArgumentNullException.ThrowIfNull(bars);
        double limit = 0;
        foreach (BarVisibility b in bars.OrderBy(x => x.LpPerCm))
        {
            if (!b.Visible) break;
            limit = b.LpPerCm;
        }
        return limit;
    }

    /// <summary>The frequency (lp/cm) of the largest Hann-windowed amplitude of the mean-removed profile, scanned from 1 to 20 lp/cm.</summary>
    private static double DominantLpPerCm(double[] profile)
    {
        if (profile.Any(double.IsNaN)) return double.NaN;
        double mean = profile.Average(), best = 0, bestF = 0;
        for (double lpcm = ScanFromLpPerCm; lpcm <= ScanToLpPerCm + 1e-9; lpcm += ScanStepLpPerCm)
        {
            double f = lpcm / MmPerCm, re = 0, im = 0;
            for (int k = 0; k < profile.Length; k++)
            {
                double u = -BarHalfWindowMm + k * BarStepMm, hann = 0.5 * (1 + Math.Cos(Math.PI * u / BarHalfWindowMm));
                re += hann * (profile[k] - mean) * Math.Cos(2 * Math.PI * f * u);
                im += hann * (profile[k] - mean) * Math.Sin(2 * Math.PI * f * u);
            }
            double a = re * re + im * im;
            if (a > best) (best, bestF) = (a, lpcm);
        }
        return bestF;
    }
}
