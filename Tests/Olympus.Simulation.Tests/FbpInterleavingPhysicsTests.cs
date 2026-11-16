using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Quarter-detector-offset interleaving in the fan-to-parallel rebinning: direct and complementary rays merge onto bins of SID·Δγ/2,
/// so a bar pattern above the channel Nyquist (≈ 8.7 lp/cm for the generic unit) is resolved with the offset and aliases without it.
/// The modulation is the bar profile's fundamental at the bar frequency over that of the ideal square wave (2/π of the bar μ).
/// </summary>
public class FbpInterleavingPhysicsTests
{
    private const double Kev = 60.0;
    private const string BarMaterial = "pmma";
    private const double BarLengthMm = 10.0, BarDepthMm = 20.0;
    private const int Bars = 12;
    private const int MeasuredPeriods = 8;
    private const double ProfileHalfHeightMm = 3.0;
    private const double FieldOfViewMm = 20.0;
    private const int Matrix = 256;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FanBeamGeometry Geometry(bool quarterOffset, int views)
    {
        FanBeamGeometry u = FanBeamGeometry.FromUnit(Unit);
        return new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, quarterOffset, views, u.FocalSpotFwhmMm);
    }

    /// <summary>Twelve PMMA bars in air, long along y, centred on the isocentre; bar width = gap = 1/(2f).</summary>
    private static PhantomDefinition BarPhantom(double lpPerCm)
    {
        double w = 10.0 / (2.0 * lpPerCm);
        var bars = Enumerable.Range(0, Bars).Select(i => new PhantomRegion($"m/bar-{i}",
            new BoxSpec(new Vec3(w, BarLengthMm, BarDepthMm)) { Transform = TransformSpec.RotZ(0, (i - (Bars - 1) / 2.0) * 2.0 * w, 0, 0) }, BarMaterial, 1)).ToList();
        return new PhantomDefinition(1, "bars", 1, "Bars", "", [new PhantomModule("m", bars)]) { WorldMaterialKey = "air-dry" };
    }

    /// <summary>Reconstructed modulation of a <paramref name="lpPerCm"/> bar pattern (Ram-Lak kernel, 0.078 mm pixels).</summary>
    internal static double Modulation(double lpPerCm, bool quarterOffset, int detectorSubRays, int focalSubRays, int views = 1000)
    {
        FanBeamGeometry g = Geometry(quarterOffset, views);
        var phantom = CompiledPhantom.Compile(BarPhantom(lpPerCm), PhantomPlacement.Default);
        var projector = new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(Kev, g.Channels),
            new ProjectorOptions { DetectorSubRays = detectorSubRays, FocalSpotSubRays = focalSubRays });
        var grid = ReconstructionGrid.ForFieldOfView(Matrix, FieldOfViewMm);
        float[] img = Fbp.ReconstructMu(projector.Project([0.0], Ct), g, FbpKernel.RamLak, grid, cancellationToken: Ct);

        double f = lpPerCm / 10.0, halfWindow = MeasuredPeriods / f / 2.0, re = 0.0, im = 0.0;
        int columns = 0;
        for (int col = 0; col < Matrix; col++)
        {
            double x = grid.X(col);
            if (Math.Abs(x) >= halfWindow) continue;
            double mean = 0.0;
            int n = 0;
            for (int row = 0; row < Matrix; row++)
            {
                if (Math.Abs(grid.Y(row)) >= ProfileHalfHeightMm) continue;
                mean += img[row * Matrix + col];
                n++;
            }
            mean /= n;
            re += mean * Math.Cos(2.0 * Math.PI * f * x);
            im += mean * Math.Sin(2.0 * Math.PI * f * x);
            columns++;
        }
        double amplitude = 2.0 * Math.Sqrt(re * re + im * im) / columns;
        double muPerMm = MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve(BarMaterial), Kev) / 10.0;
        return amplitude / (2.0 / Math.PI * muPerMm);
    }

    [Fact]
    public void Interleaved_rebinning_uses_half_the_channel_pitch_over_a_half_turn()
    {
        FanBeamGeometry g = Geometry(true, 360), plain = Geometry(false, 360);
        Disc[] disc = [new(0, 0, 50, 0.02)];
        ParallelSinogram a = FanToParallelRebinning.Rebin(FanSinogram(g, disc), g, 0, Ct);
        ParallelSinogram b = FanToParallelRebinning.Rebin(FanSinogram(plain, disc), plain, 0, Ct);
        Assert.Equal(g.SourceToIsocentreMm * g.ChannelPitchRad / 2.0, a.BinSpacingMm, 12);
        Assert.Equal(plain.SourceToIsocentreMm * plain.ChannelPitchRad, b.BinSpacingMm, 12);
        Assert.Equal(180, a.Views);
        Assert.Equal(Math.PI / 2.0 + Math.PI * 179 / 180, a.AngleRad(179), 12);
        // The Nyquist frequency at the isocentre: 0.5/Δs, about 17.3 lp/cm interleaved and 8.7 without the offset.
        Assert.InRange(5.0 / a.BinSpacingMm, 17.0, 17.6);
        Assert.InRange(5.0 / b.BinSpacingMm, 8.5, 8.8);
    }

    [Fact]
    public void An_odd_view_count_rebins_onto_a_full_set_of_half_turn_views()
    {
        FanBeamGeometry g = Geometry(true, 361);
        Disc[] discs = [new(0, 0, 100, 0.02), new(30, -40, 10, 0.02)];
        ParallelSinogram par = FanToParallelRebinning.Rebin(FanSinogram(g, discs), g, 0, Ct);
        Assert.Equal(361, par.Views);
        double worst = 0.0;
        for (int j = 0; j < par.Views; j += 7)
            for (int i = 0; i < par.Bins; i++)
            {
                double theta = par.AngleRad(j), s = par.FirstBinMm + i * par.BinSpacingMm;
                if (DistanceToEdges(theta, s, discs) > 3.0) worst = Math.Max(worst, Math.Abs(par[0, j, i] - ParallelValue(theta, s, discs)));
            }
        Assert.True(worst < 1e-2, $"worst error away from edges {worst:E3}");
    }

    [Fact]
    public void Quarter_offset_resolves_12_lp_per_cm_and_without_it_the_pattern_aliases()
    {
        // Nominal rays (no aperture or focal-spot blur), so only the sampling decides: 12 lp/cm lies between the 8.7 lp/cm channel
        // Nyquist and the 17.3 lp/cm interleaved one. Measured 0.293 with the offset, 0.056 without (the explicit report below).
        double with = Modulation(12.0, quarterOffset: true, 1, 1);
        double without = Modulation(12.0, quarterOffset: false, 1, 1);
        Assert.True(with > 0.2, $"12 lp/cm modulation with the quarter offset {with:F3}");
        Assert.True(without < 0.1, $"12 lp/cm modulation without the quarter offset {without:F3} (should alias)");
    }

    /// <summary>Explicit: modulation by frequency, nominal rays and the default 5 × 5 sub-rays, to %TEMP%/olympus-interleave-mtf-report.txt.</summary>
    [Fact(Explicit = true)]
    public void Report_reconstructed_modulation_by_frequency()
    {
        var lines = new List<string> { "lp/cm | offset 1x1 | no offset 1x1 | offset 5x5 | no offset 5x5" };
        double limit1 = 0, limit5 = 0;
        for (double lp = 4; lp <= 18; lp += 1)
        {
            double a = Modulation(lp, true, 1, 1), b = Modulation(lp, false, 1, 1), c = Modulation(lp, true, 5, 5), d = Modulation(lp, false, 5, 5);
            if (a >= 0.1) limit1 = lp;
            if (c >= 0.1) limit5 = lp;
            lines.Add(FormattableString.Invariant($"{lp,5:F0} | {a,10:F3} | {b,13:F3} | {c,10:F3} | {d,13:F3}"));
        }
        lines.Add(FormattableString.Invariant($"Highest frequency with modulation >= 0.10 (quarter offset): {limit1:F0} lp/cm nominal rays, {limit5:F0} lp/cm 5x5 sub-rays"));
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-interleave-mtf-report.txt"), lines);
        Assert.True(limit1 >= 12, string.Join(Environment.NewLine, lines));
    }
}
