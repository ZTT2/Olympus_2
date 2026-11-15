using System.Globalization;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.1b (explicit): the ACR module 4 bar patterns (4–12 lp/cm, aluminium bars in polystyrene at 50 mm from the centre) reconstructed
/// with the Bone kernel, Realistic geometry (1000 views, the default 5 × 5 sub-rays, 70 keV). Each pattern is reconstructed on a 20 mm
/// grid (0.078 mm pixels) centred on it and profiled across its bars (averaged over ±3 mm along them). Modulation: the profile's
/// amplitude (mean removed, Hann window over ±6 mm) at the bar frequency f over that of the ideal square wave ((2/π)·Δμ); alias
/// modulation: the same at 2·f_N − f, f_N = 1/(2·SID·Δγ) ≈ 8.7 lp/cm the channel Nyquist frequency, where a pattern above f_N folds
/// when the samples are not interleaved. Acceptance with the quarter-detector offset: no alias above <see cref="MaxAlias"/> for the
/// patterns whose alias frequency the window resolves from f (10 and 12 lp/cm; at 9 lp/cm the alias at 8.3 lp/cm lies inside the
/// window's main lobe), the modulation falls monotonically with f (no aliased bump), it never exceeds the analytic presampling MTF
/// (<see cref="Blur"/>) times the kernel window (the interpolations only lose more), and it is at least the modulation without the
/// offset from 6 lp/cm up (half-pitch sampling). Report: %TEMP%/olympus-bars-report.txt.
/// </summary>
public class BlurPhysicsTests
{
    private const double Kev = 70.0;
    private const double BarZMm = 119.0;
    private const double GridFovMm = 20.0;
    private const int Matrix = 256;
    private const double HalfWindowMm = 6.0, HalfHeightMm = 3.0, SampleStepMm = 0.02;
    private const double MaxAlias = 0.02;
    private const double AliasResolutionLpPerCm = 2.0; // Hann main-lobe half width over a 12 mm window ≈ 2/12 mm⁻¹ = 1.7 lp/cm
    private const double MtfSlack = 0.02;
    private const double CompareFromLpPerCm = 6.0;

    private static FanBeamGeometry Geometry(bool offset)
    {
        FanBeamGeometry u = FanBeamGeometry.FromUnit(CtTestHelpers.Unit);
        return new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, offset, u.ViewsPerRotation, u.FocalSpotFwhmMm);
    }

    private sealed record Pattern(double LpPerCm, double CentreX, double CentreY, double DirX, double DirY);

    /// <summary>The bar squares of module 4 in the scanner frame (the default placement flips y).</summary>
    private static List<Pattern> Patterns(PhantomDefinition acr) => acr.AllRegions
        .Where(r => r.Id.StartsWith("m4/bars-", StringComparison.Ordinal) && !r.Id.Contains("-bar-", StringComparison.Ordinal))
        .Select(r =>
        {
            TransformSpec t = ((BoxSpec)r.Solid).Transform!;
            double f = double.Parse(r.Id["m4/bars-".Length..^"lpcm".Length], CultureInfo.InvariantCulture), turn = t.RotationDeg * Math.PI / 180;
            return new Pattern(f, t.TranslationMm.X, -t.TranslationMm.Y, Math.Cos(turn), -Math.Sin(turn));
        }).OrderBy(p => p.LpPerCm).ToList();

    private static double Bilinear(float[] img, ReconstructionGrid g, double x, double y)
    {
        double u = (x - g.X(0)) / g.PixelSpacingMm, v = (y - g.Y(0)) / g.PixelSpacingMm;
        int i = (int)Math.Floor(v), j = (int)Math.Floor(u);
        if (i < 0 || j < 0 || i + 1 >= g.Matrix || j + 1 >= g.Matrix) return 0.0;
        double fy = v - i, fx = u - j;
        float a = img[i * g.Matrix + j], b = img[i * g.Matrix + j + 1], c = img[(i + 1) * g.Matrix + j], d = img[(i + 1) * g.Matrix + j + 1];
        return (1 - fy) * ((1 - fx) * a + fx * b) + fy * ((1 - fx) * c + fx * d);
    }

    /// <summary>
    /// Amplitude of the profile across the bars at <paramref name="lpPerCm"/>: mean removed and a Hann window applied (the window would
    /// otherwise leak the large mean and the bars' own frequency into every other frequency), corrected by the window's gain.
    /// </summary>
    private static double Amplitude(double[] profile, double lpPerCm)
    {
        double f = lpPerCm / 10.0, mean = profile.Average(), re = 0.0, im = 0.0, gain = 0.0;
        for (int k = 0; k < profile.Length; k++)
        {
            double u = -HalfWindowMm + k * SampleStepMm, w = 0.5 * (1.0 + Math.Cos(Math.PI * u / HalfWindowMm));
            re += w * (profile[k] - mean) * Math.Cos(2 * Math.PI * f * u);
            im += w * (profile[k] - mean) * Math.Sin(2 * Math.PI * f * u);
            gain += w;
        }
        return 2.0 * Math.Sqrt(re * re + im * im) / gain;
    }

    private static List<(Pattern P, double Modulation, double Alias)> Measure(bool offset, CancellationToken ct)
    {
        PhantomDefinition acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        FanBeamGeometry g = Geometry(offset);
        var projector = new AnalyticProjector(CompiledPhantom.Compile(acr, PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, g,
            ProjectorSpectrum.Monoenergetic(Kev, g.Channels));
        Sinogram sino = projector.Project([BarZMm], ct);
        double dmu = (MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("aluminium-6061"), Kev)
            - MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("polystyrene"), Kev)) / 10.0;
        double nyquist = 5.0 / (g.SourceToIsocentreMm * g.ChannelPitchRad); // lp/cm
        var result = new List<(Pattern, double, double)>();
        foreach (Pattern p in Patterns(acr))
        {
            var grid = new ReconstructionGrid(Matrix, GridFovMm / Matrix, p.CentreX, p.CentreY);
            float[] img = Fbp.ReconstructMu(sino, g, FbpKernel.Bone, grid, cancellationToken: ct);
            int n = (int)Math.Round(2 * HalfWindowMm / SampleStepMm) + 1, across = (int)Math.Round(2 * HalfHeightMm / SampleStepMm) + 1;
            var profile = new double[n];
            for (int k = 0; k < n; k++)
            {
                double u = -HalfWindowMm + k * SampleStepMm, sum = 0.0;
                for (int l = 0; l < across; l++)
                {
                    double v = -HalfHeightMm + l * SampleStepMm;
                    sum += Bilinear(img, grid, p.CentreX + u * p.DirX - v * p.DirY, p.CentreY + u * p.DirY + v * p.DirX);
                }
                profile[k] = sum / across;
            }
            double ideal = 2.0 / Math.PI * dmu;
            double alias = p.LpPerCm > nyquist ? Amplitude(profile, 2 * nyquist - p.LpPerCm) / ideal : 0.0;
            result.Add((p, Amplitude(profile, p.LpPerCm) / ideal, alias));
        }
        return result;
    }

    [Fact(Explicit = true)]
    public void Acr_bar_patterns_are_free_of_aliasing_to_12_lp_per_cm_with_the_bone_kernel()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var with = Measure(true, ct);
        var without = Measure(false, ct);
        FanBeamGeometry g = Geometry(true);
        CultureInfo c = CultureInfo.InvariantCulture;
        var lines = new List<string> { "lp/cm | modulation (offset) | alias (offset) | modulation (no offset) | alias (no offset) | presampling MTF x Bone window" };
        var failures = new List<string>();
        double nyquist = 5.0 / (g.SourceToIsocentreMm * g.ChannelPitchRad);
        for (int i = 0; i < with.Count; i++)
        {
            double f = with[i].P.LpPerCm, analytic = Blur.PresamplingMtf(g, f / 10.0) * FbpKernel.Bone.WindowGain(f / 10.0, 1.0);
            lines.Add(string.Create(c, $"{f,5:F0} | {with[i].Modulation,19:F3} | {with[i].Alias,14:F3} | {without[i].Modulation,22:F3} | {without[i].Alias,17:F3} | {analytic:F3}"));
            if (f > nyquist && Math.Abs(2 * nyquist - 2 * f) >= AliasResolutionLpPerCm && with[i].Alias > MaxAlias)
                failures.Add(string.Create(c, $"{f} lp/cm aliases with the offset ({with[i].Alias:F3})"));
            if (i > 0 && with[i].Modulation >= with[i - 1].Modulation) failures.Add(string.Create(c, $"{f} lp/cm: modulation does not fall"));
            if (with[i].Modulation > analytic + MtfSlack) failures.Add(string.Create(c, $"{f} lp/cm: modulation above the analytic presampling MTF x window"));
            if (f >= CompareFromLpPerCm && with[i].Modulation < without[i].Modulation && with[i].Modulation > MaxAlias)
                failures.Add(string.Create(c, $"{f} lp/cm: the interleaved sampling resolves less than the plain one"));
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-bars-report.txt"), lines);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, lines.Concat(failures)));
    }
}
