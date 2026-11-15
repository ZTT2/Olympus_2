using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 3.2a: the default sub-ray pattern gives the system MTF sinc(a·f)·exp(−2π²σ²f²) (box detector aperture a and Gaussian focal
/// spot σ, both projected to the isocentre) within 0.03 up to 15 lp/cm. Measured in the projection domain: a weak edge at the isocentre
/// is stepped across one channel's ray in 2 µm steps; the derivative of that edge response is the line spread, whose Fourier transform is
/// the MTF.
/// </summary>
public class AnalyticProjectorMtfTests
{
    private const double Kev = 60.0;
    private const double StepMm = 0.002;
    private const double HalfRangeMm = 1.5;
    private const double MaxLpPerMm = 1.5; // 15 lp/cm
    private const double Tolerance = 0.03;

    private static readonly FanBeamGeometry UnitGeometry = FanBeamGeometry.FromUnit(BuiltInDefinitions.Units.Get("generic-ct-64@1"));

    /// <summary>A 1 mm (x) by 40 mm (y) water sheet at 1 % density whose +y face is at <paramref name="edgeYMm"/> (scanner frame).</summary>
    private static double EdgeResponse(FanBeamGeometry g, ProjectorOptions o, int channel, double edgeYMm)
    {
        var sheet = new PhantomRegion("m/sheet", new BoxSpec(new Vec3(1, 40, 20)), "water", 0) { DensityScale = 0.01 };
        var phantom = new PhantomDefinition(1, "edge", 1, "Edge", "", [new PhantomModule("m", [sheet])]);
        var placed = CompiledPhantom.Compile(phantom, new PhantomPlacement(0, edgeYMm - 20, 0, 0, PatientOrientation.HeadFirst));
        return new AnalyticProjector(placed, PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(Kev, g.Channels), o).ProjectRay(0, channel, 0.0);
    }

    private static double MaxMtfError(int detectorSubRays, int focalSubRays)
    {
        FanBeamGeometry g = new(UnitGeometry.SourceToIsocentreMm, UnitGeometry.SourceToDetectorMm, UnitGeometry.Channels, UnitGeometry.ChannelPitchRad,
            UnitGeometry.QuarterDetectorOffset, 1, UnitGeometry.FocalSpotFwhmMm);
        var o = new ProjectorOptions { DetectorSubRays = detectorSubRays, FocalSpotSubRays = focalSubRays };
        int channel = g.Channels / 2;
        double y0 = g.SourceToIsocentreMm * Math.Tan(g.ChannelAngleRad(channel)); // where the channel's ray crosses x = 0 (view 0: source on +x)
        int n = (int)Math.Round(2 * HalfRangeMm / StepMm);
        double[] esf = Enumerable.Range(0, n + 1).Select(k => EdgeResponse(g, o, channel, y0 - HalfRangeMm + k * StepMm)).ToArray();
        double a = g.SourceToIsocentreMm * g.ChannelPitchRad;
        double sigma = g.FocalSpotFwhmMm / SubRayPattern.FwhmPerSigma * (g.SourceToDetectorMm - g.SourceToIsocentreMm) / g.SourceToDetectorMm;
        double total = esf[^1] - esf[0];
        Assert.True(Math.Abs(total) > 0.0);
        double worst = 0.0;
        for (double f = 0.0; f <= MaxLpPerMm + 1e-9; f += 0.05)
        {
            double re = 0.0, im = 0.0;
            for (int k = 0; k < n; k++)
            {
                double de = esf[k + 1] - esf[k], y = -HalfRangeMm + (k + 0.5) * StepMm;
                re += de * Math.Cos(2 * Math.PI * f * y);
                im += de * Math.Sin(2 * Math.PI * f * y);
            }
            double measured = Math.Sqrt(re * re + im * im) / Math.Abs(total);
            double x = Math.PI * a * f;
            double analytic = (x == 0.0 ? 1.0 : Math.Sin(x) / x) * Math.Exp(-2 * Math.PI * Math.PI * sigma * sigma * f * f);
            worst = Math.Max(worst, Math.Abs(measured - analytic));
        }
        return worst;
    }

    [Fact]
    public void Default_sub_rays_match_the_analytic_system_mtf_to_15_lp_per_cm()
    {
        var defaults = new ProjectorOptions();
        double err = MaxMtfError(defaults.DetectorSubRays, defaults.FocalSpotSubRays);
        Assert.True(err <= Tolerance, $"Default {defaults.DetectorSubRays} x {defaults.FocalSpotSubRays} sub-rays: MTF off by {err:F4}.");
    }

    [Fact(Explicit = true)]
    public void Report_mtf_error_by_sub_ray_count()
    {
        var lines = new[] { (1, 1), (3, 3), (5, 1), (5, 3), (5, 5), (7, 7) }
            .Select(p => FormattableString.Invariant($"{p.Item1} x {p.Item2}: max |MTF - analytic| = {MaxMtfError(p.Item1, p.Item2):F4}"));
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-mtf-report.txt"), lines);
    }

    [Fact]
    public void A_single_nominal_ray_does_not()
    {
        double err = MaxMtfError(1, 1);
        Assert.True(err > Tolerance, $"1 x 1 sub-rays: MTF off by only {err:F4}.");
    }
}
