using System.Globalization;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// Calibrates a Siemens-style kernel to a simulated unit (plan step 5.7c2, §2.4): the filter is the kernel's target image MTF divided
/// by the unit's modelled blur (<see cref="SystemMtf"/>), so a reconstructed wire near the isocentre reaches the target ρ50 on every unit
/// that can reach it.
/// <list type="number">
/// <item><b>Analytic step.</b> A(f) = T(f)/M_sys(f) up to f_s, the first frequency where T &lt; <see cref="StopLevel"/> or A reaches
/// <see cref="MaxGain"/>; above it T(f)/M_sys(f_s) tapered (<see cref="KernelCalibration"/>).</item>
/// <item><b>Reachability</b> (decided on the analytic target): the kernel is limited when the gain limit binds before T falls to
/// <see cref="StopLevel"/>, when T is still above it at the unit's Nyquist frequency, or when its target ρ10 exceeds
/// <see cref="MaxTargetRho10LpPerCm"/>; it then runs at the largest frequency scale k of its target that meets all three (bisection).</item>
/// <item><b>Wire check.</b> A noise-free <see cref="WireDiameterMm"/> wire <see cref="WireOffsetMm"/> off the rotation axis is projected
/// through the unit's continuous aperture and focal spot, rebinned, filtered and backprojected on a <see cref="WirePixelMm"/> grid; its
/// MTF (<see cref="Mtf.Wire"/>) gives the reached ρ50. A limited kernel is only checked. For an unlimited one off its aim by more than
/// <see cref="WireTolerance"/>, k is corrected by a secant step and the wire measured again, at most <see cref="MaxWireMeasurements"/>
/// wire images in all; a correction never takes k past the largest scale that meets every limit, and one that would becomes limited there.</item>
/// </list>
/// It runs on first use, in the stage cache, keyed by <see cref="KeyText"/> (every M_sys parameter, the kernel, the table and this
/// calibrator's version; never mAs or seed), so no tables are embedded.
/// </summary>
public static class KernelCalibrator
{
    /// <summary>A_max, the largest gain of A over the ramp (plan §2.4: higher gains multiply noise invisibly to every MTF test).</summary>
    public const double MaxGain = 3.0;

    /// <summary>The target level below which A stops dividing by M_sys (plan §2.4: T &lt; 0.10; 0.02 left the gain at 3 at 13–15 lp/cm).</summary>
    public const double StopLevel = 0.10;

    /// <summary>The Hann taper above f_s ends at min(f_N, this × f_s) (plan §2.4; gives ρ2/ρ10 ≈ 1.24, as Korea 2007 measured for B30).</summary>
    public const double TaperEndOverStop = 1.5;

    /// <summary>
    /// The largest target ρ10, lp/cm (plan §2.4 step 3, for <c>generic-ct-64@1</c>): beyond it ≥ 5 % of a kernel's noise variance sits above
    /// <see cref="ResolvableLpPerCm"/>, which the unit cannot resolve.
    /// </summary>
    public const double MaxTargetRho10LpPerCm = 12.3;

    /// <summary>The highest frequency the generic unit resolves, lp/cm (plan §2.4; the 5 % noise-variance check is made above it).</summary>
    public const double ResolvableLpPerCm = 13.9;

    /// <summary>The wire check's tolerance on ρ50, relative (plan §2.4 step 2: a secant correction when off by more than 1 %).</summary>
    public const double WireTolerance = 0.01;

    /// <summary>Wire images at most: the first and up to two secant corrections.</summary>
    public const int MaxWireMeasurements = 3;

    /// <summary>The wire's diameter, mm (plan §2.4 step 2: a 0.1 mm tungsten-equivalent wire; its own transfer is divided out).</summary>
    public const double WireDiameterMm = 0.1;

    /// <summary>
    /// The wire's distance from the rotation axis, mm (along +x). On the axis every view samples the wire at the same phase of the parallel
    /// bins, so the bins' aliases add coherently: on <c>generic-ct-64@1</c> the wire read 1.1 % above M_sys at 6 lp/cm, 6 % at 10 and 14 %
    /// at 12. Here the phase turns through many bins over the views and the aliases average out: the wire's MTF (Ram-Lak) is within 0.2 %
    /// of M_sys up to 12 lp/cm with the Realistic (1000 views) and Preview (360 views) recipes, the view interpolation's azimuthal blur
    /// included (1 mm: 0.5 %; 2 mm: 1.2 % at 12 lp/cm, a Bessel lobe; 5 mm: 0.9 % low with 360 views).
    /// </summary>
    public const double WireOffsetMm = 3.0;

    /// <summary>Pixel size of the wire image, mm (plan §2.4 step 2: a 0.1 mm grid; Nyquist 50 lp/cm).</summary>
    public const double WirePixelMm = 0.1;

    /// <summary>Matrix of the wire image (plan §2.4 step 5: a 256² wire check), centred on the wire.</summary>
    public const int WireMatrix = 256;

    /// <summary>Radius of the wire's PSF region, mm (its background ring to 1.5× stays inside the 25.6 mm image).</summary>
    public const double WireRoiRadiusMm = 8.0;

    /// <summary>Zero padding of the wire's FFT (0.2 lp/cm frequency samples; ρ50 is interpolated between them).</summary>
    public const int WireZeroPadFactor = 2;

    /// <summary>The calibrator's version, part of every calibration key: bump when the method changes.</summary>
    public const string Version = "kernel-calibrator@2";

    /// <summary>Wire projection: at least this many points across the box aperture.</summary>
    public const int WireApertureSamples = 32;

    /// <summary>Wire projection: at least this many points across the focal spot (0.24 σ apart, 0.03 mm at the isocentre on the generic unit).</summary>
    public const int WireFocalSamples = 33;

    /// <summary>Wire projection: the focal spot is sampled over ± this many σ (the Gaussian's weight beyond is 6e-5).</summary>
    public const double WireFocalHalfRangeSigma = 4.0;

    /// <summary>
    /// Wire projection: the quadrature points are at most this far apart at the wire, mm (a third of the wire's diameter), across the aperture
    /// and across the focal spot's shadow, whatever the unit's aperture and focal spot.
    /// </summary>
    public const double WireQuadratureStepMm = WireDiameterMm / 3.0;

    /// <summary>Frequency step of the analytic scans, lp/cm (then refined by bisection).</summary>
    private const double ScanStepLpPerCm = 0.005;

    private const int Bisections = 50;

    /// <summary>The smallest frequency scale searched for a limited kernel (no unit in use needs less).</summary>
    private const double MinScale = 0.05;

    /// <summary>The largest frequency scale searched above an unlimited kernel's own target (a correction is a few %).</summary>
    private const double MaxScale = 4.0;

    /// <summary>Growth of the upward search for an unlimited kernel's largest scale.</summary>
    private const double ScaleSearchFactor = 1.25;

    /// <summary>Attenuation of the wire, 1/mm (any value: the check is linear and the MTF normalised).</summary>
    private const double WireMuPerMm = 1.0;

    /// <summary>
    /// The calibration key text of <paramref name="kernel"/> on <paramref name="system"/>: the kernel (short name: the scan-mode letter does
    /// not change the filter), every M_sys parameter, the table version and <see cref="Version"/>.
    /// </summary>
    public static string KeyText(SiemensStyleKernel kernel, SystemMtf system)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(system);
        return $"kernel={kernel.Kernel.ShortName};table={kernel.Table.KeyAtVersion};calibrator={Version};{system.KeyText()}";
    }

    /// <summary>
    /// The analytic step and reachability only (no wire check): what the dialog's "≈" readout shows before the calibration has run.
    /// <paramref name="key"/> is stored as the result's key (<see cref="KeyText"/> when null).
    /// </summary>
    public static KernelCalibration Analytic(SiemensStyleKernel kernel, SystemMtf system, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(system);
        SiemensStyleTarget target = SiemensStyleKernels.Target(kernel.Kernel, kernel.Table);
        string k = key ?? KeyText(kernel, system);
        if (!IsLimited(target, system, 1.0)) return Build(kernel, target, system, 1.0, false, target.Rho50LpPerCm, k);
        double lo = LargestScale(kernel, target, system, MinScale, 1.0);
        return Build(kernel, target, system, lo, true, lo * target.Rho50LpPerCm, k);
    }

    /// <summary>
    /// The full calibration: <see cref="Analytic"/>, then the wire check (a limited kernel is only checked; an unlimited one gets up to two
    /// secant corrections of the frequency scale, never past the largest scale that meets every limit). Reports 0–1 to
    /// <paramref name="progress"/>; uses at most <paramref name="maxThreads"/> threads (0 = all).
    /// </summary>
    public static KernelCalibration Calibrate(SiemensStyleKernel kernel, SystemMtf system, string? key = null, int maxThreads = 0,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ParallelSinogram? wire = null;
        MtfCurve Measure(KernelCalibration trial)
        {
            if (wire is null)
            {
                wire = FanToParallelRebinning.Rebin(WireSinogram(system, WireOffsetMm, maxThreads, cancellationToken), system.Geometry, maxThreads, cancellationToken);
                progress?.Report(1.0 / (MaxWireMeasurements + 1));
            }
            return WireMtf(wire, trial, maxThreads, cancellationToken);
        }
        return Calibrate(kernel, system, key, Measure, progress, cancellationToken);
    }

    /// <summary>The full calibration with the wire measured by <paramref name="measureWire"/> (the real wire, or a test's stand-in).</summary>
    internal static KernelCalibration Calibrate(SiemensStyleKernel kernel, SystemMtf system, string? key, Func<KernelCalibration, MtfCurve> measureWire,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        KernelCalibration analytic = Analytic(kernel, system, key);
        SiemensStyleTarget target = SiemensStyleKernels.Target(kernel.Kernel, kernel.Table);
        bool limited = analytic.Limited;
        double aim = analytic.AimRho50LpPerCm, scale = analytic.FrequencyScale;
        double maxScale = limited ? scale : LargestUnlimitedScale(kernel, target, system);

        var tried = new List<(double Scale, double Rho50, double Rho10)>();
        for (int n = 0; ; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            KernelCalibration trial = Build(kernel, target, system, scale, limited, aim, analytic.Key);
            MtfCurve curve = measureWire(trial);
            tried.Add((scale, curve.FrequencyAt(SiemensStyleTarget.HalfLevel), curve.FrequencyAt(SiemensStyleTarget.TenthLevel)));
            progress?.Report(Math.Min(1.0, (n + 2.0) / (MaxWireMeasurements + 1)));
            double measured = tried[^1].Rho50;
            if (limited || !double.IsFinite(measured) || Math.Abs(measured / aim - 1.0) <= WireTolerance || n + 1 >= MaxWireMeasurements) break;
            double next = tried.Count == 1
                ? scale * aim / measured
                : tried[^1].Scale + (aim - measured) * (tried[^1].Scale - tried[^2].Scale) / (measured - tried[^2].Rho50);
            if (!(next > 0) || !double.IsFinite(next)) break;
            if (next >= maxScale)
            {
                // the correction reaches a limit (gain, Nyquist or the ρ10 cap): the kernel is limited there and measured once more
                next = maxScale;
                limited = true;
            }
            scale = next;
        }
        var best = limited ? tried[^1] : tried.Where(t => double.IsFinite(t.Rho50)).DefaultIfEmpty(tried[0]).MinBy(t => Math.Abs(t.Rho50 - aim));
        progress?.Report(1.0);
        (double stop, double peak, _) = StopOf(target, system, best.Scale);
        return new KernelCalibration(kernel, target, system, best.Scale, stop, peak, limited, aim, analytic.Key)
        {
            WireRho50LpPerCm = best.Rho50, WireRho10LpPerCm = best.Rho10, WireMeasurements = tried.Count,
        };
    }

    /// <summary>The first frequency (lp/cm) up to <paramref name="maxLpPerCm"/> where <paramref name="mtf"/> falls below <paramref name="level"/>; NaN if it never does.</summary>
    public static double FirstBelow(Func<double, double> mtf, double level, double maxLpPerCm)
    {
        ArgumentNullException.ThrowIfNull(mtf);
        double prev = 0.0;
        for (double f = ScanStepLpPerCm; f <= maxLpPerCm; f += ScanStepLpPerCm)
        {
            if (mtf(f) >= level)
            {
                prev = f;
                continue;
            }
            double lo = prev, hi = f;
            for (int i = 0; i < Bisections; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (mtf(mid) >= level) lo = mid;
                else hi = mid;
            }
            return 0.5 * (lo + hi);
        }
        return double.NaN;
    }

    /// <summary>
    /// The MTF of the noise-free wire image (<see cref="WireSinogram"/> rebinned, with the wire at x = <paramref name="wireXMm"/>) filtered
    /// with <paramref name="window"/> (lp/cm), on a <see cref="WireMatrix"/>² grid centred on the wire.
    /// </summary>
    public static MtfCurve WireMtf(ParallelSinogram wire, IKernelWindow window, int maxThreads = 0, CancellationToken cancellationToken = default,
        double wireXMm = WireOffsetMm)
    {
        ParallelSinogram filtered = RampFilter.Apply(wire, window, maxThreads, cancellationToken);
        var grid = new ReconstructionGrid(WireMatrix, WirePixelMm, wireXMm, 0.0);
        float[] image = PixelDrivenBackprojection.Backproject(filtered, grid, maxThreads, null, cancellationToken);
        double centre = (WireMatrix - 1) / 2.0;
        return Mtf.Wire(image, WireMatrix, WirePixelMm, centre, centre, WireRoiRadiusMm, WireDiameterMm, WireZeroPadFactor);
    }

    /// <summary>
    /// The fan-beam line integrals of the <see cref="WireDiameterMm"/> wire at (<paramref name="wireXMm"/>, 0) (default
    /// <see cref="WireOffsetMm"/> off the axis) through the unit's continuous box aperture and Gaussian focal spot: a midpoint rule over the
    /// aperture times Gaussian-weighted points over ±<see cref="WireFocalHalfRangeSigma"/> σ of the focal spot, with at least
    /// <see cref="WireApertureSamples"/> and <see cref="WireFocalSamples"/> points and never more than <see cref="WireQuadratureStepMm"/>
    /// apart at the wire, so any aperture the unit accepts is integrated, not sampled in strips. (The projector's few sub-rays, 0.12–0.19 mm
    /// apart at the isocentre, alias a 0.1 mm wire; on extended objects they match the continuous blur, AnalyticProjectorMtfPhysicsTests.)
    /// Line integrals are averaged, the wire being thin.
    /// </summary>
    public static Sinogram WireSinogram(SystemMtf system, double wireXMm = WireOffsetMm, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(system);
        FanBeamGeometry g = system.Geometry;
        double r = WireDiameterMm / 2.0, sigma = g.FocalSpotFwhmMm / SubRayPattern.FwhmPerSigma;
        double sourceToWire = g.SourceToIsocentreMm + Math.Abs(wireXMm);
        int apertureSamples = Math.Max(WireApertureSamples, (int)Math.Ceiling(sourceToWire * g.DetectorApertureRad / WireQuadratureStepMm));
        // the focal spot's shadow at the wire is at most σ·(SDD − SID + |x|)/SDD wide per σ
        double shadow = sigma * (g.SourceToDetectorMm - g.SourceToIsocentreMm + Math.Abs(wireXMm)) / g.SourceToDetectorMm;
        int focalSamples = sigma > 0 ? Math.Max(WireFocalSamples, (int)Math.Ceiling(2.0 * WireFocalHalfRangeSigma * shadow / WireQuadratureStepMm)) : 1;
        var focalOffsets = new double[focalSamples];
        var focalWeights = new double[focalSamples];
        for (int f = 0; f < focalSamples; f++)
        {
            double x = ((f + 0.5) / focalSamples * 2.0 - 1.0) * WireFocalHalfRangeSigma;
            focalOffsets[f] = x * sigma;
            focalWeights[f] = Math.Exp(-0.5 * x * x);
        }
        double focalSum = focalWeights.Sum();
        for (int f = 0; f < focalSamples; f++) focalWeights[f] /= focalSum * apertureSamples;
        var apertureOffsets = new double[apertureSamples];
        for (int d = 0; d < apertureSamples; d++) apertureOffsets[d] = ((d + 0.5) / apertureSamples - 0.5) * g.DetectorApertureRad;
        // a channel's rays pass the wire within this of its nominal ray (half the aperture and the focal spot's ±4σ, both at the wire)
        double reach = r + sourceToWire * g.DetectorApertureRad + WireFocalHalfRangeSigma * sigma;

        var sino = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
        var po = new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
        Parallel.For(0, g.ViewsPerRotation, po, v =>
        {
            var sources = new Vec3[focalSamples];
            for (int f = 0; f < focalSamples; f++) sources[f] = g.SourcePosition(v, 0.0, focalOffsets[f]);
            long row = sino.Index(0, v, 0);
            for (int c = 0; c < g.Channels; c++)
            {
                double gamma = g.ChannelAngleRad(c);
                (Ray nominal, _) = g.NominalRay(v, c, 0.0);
                if (Math.Abs(Cross(nominal, wireXMm)) > reach) continue; // no ray of this channel reaches the wire
                double sum = 0.0;
                for (int d = 0; d < apertureSamples; d++)
                {
                    Vec3 to = g.DetectorPoint(v, gamma + apertureOffsets[d], 0.0);
                    for (int f = 0; f < focalSamples; f++)
                    {
                        (Ray ray, _) = FanBeamGeometry.RayBetween(sources[f], to);
                        double cross = Cross(ray, wireXMm), q = r * r - cross * cross;
                        if (q > 0.0) sum += focalWeights[f] * 2.0 * Math.Sqrt(q) * WireMuPerMm;
                    }
                }
                sino.Values[row + c] = (float)sum;
            }
        });
        return sino;
    }

    /// <summary>"Br40: f_s 6.12, peak 1.18, limited no" style summary for logs and reports (invariant culture).</summary>
    public static string Describe(KernelCalibration c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return string.Create(CultureInfo.InvariantCulture,
            $"{c.Kernel.Kernel.ShortName}: target rho50 {c.TargetRho50LpPerCm:0.000}, aim {c.AimRho50LpPerCm:0.000}, analytic {c.AnalyticRho50LpPerCm:0.000}/{c.AnalyticRho10LpPerCm:0.000}, "
            + $"wire {c.WireRho50LpPerCm:0.000}/{c.WireRho10LpPerCm:0.000} ({c.WireMeasurements} images), k {c.FrequencyScale:0.0000}, c {c.CutoffLpPerCm:0.000}, "
            + $"f_s {c.StopLpPerCm:0.000}, peak {c.PeakGain:0.000}, limited {(c.Limited ? "yes" : "no")}");
    }

    /// <summary>The signed distance of <paramref name="ray"/> (unit direction) from the wire's axis at (<paramref name="wireXMm"/>, 0), mm.</summary>
    private static double Cross(Ray ray, double wireXMm) => (ray.Origin.X - wireXMm) * ray.Direction.Y - ray.Origin.Y * ray.Direction.X;

    private static KernelCalibration Build(SiemensStyleKernel kernel, SiemensStyleTarget target, SystemMtf system, double scale, bool limited, double aim, string key)
    {
        (double stop, double peak, _) = StopOf(target, system, scale);
        return new KernelCalibration(kernel, target, system, scale, stop, peak, limited, aim, key);
    }

    /// <summary>The largest scale an unlimited kernel (unlimited at k = 1) can run at before a limit binds (a ceiling for the wire's correction).</summary>
    private static double LargestUnlimitedScale(SiemensStyleKernel kernel, SiemensStyleTarget target, SystemMtf system)
    {
        double lo = 1.0, hi = lo * ScaleSearchFactor;
        while (!IsLimited(target, system, hi))
        {
            lo = hi;
            hi *= ScaleSearchFactor;
            if (hi > MaxScale) return lo;
        }
        return LargestScale(kernel, target, system, lo, hi);
    }

    /// <summary>The largest scale in [<paramref name="lo"/>, <paramref name="hi"/>) at which the kernel is not limited (bisection; limited at <paramref name="hi"/>).</summary>
    private static double LargestScale(SiemensStyleKernel kernel, SiemensStyleTarget target, SystemMtf system, double lo, double hi)
    {
        if (IsLimited(target, system, lo))
            throw new InvalidOperationException($"{kernel.Name}: this unit cannot make even {lo} of the kernel's target (gain limit {MaxGain}).");
        for (int i = 0; i < Bisections; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (IsLimited(target, system, mid)) hi = mid;
            else lo = mid;
        }
        return lo;
    }

    /// <summary>
    /// Limited at scale <paramref name="scale"/>: the gain limit binds (or the target is still above the stop level at Nyquist) before the
    /// target falls to the stop level, or the scaled target's ρ10 is too high.
    /// </summary>
    private static bool IsLimited(SiemensStyleTarget target, SystemMtf system, double scale) =>
        StopOf(target, system, scale).Bound || scale * target.Rho10LpPerCm > MaxTargetRho10LpPerCm;

    /// <summary>
    /// f_s, the peak gain below it and whether a limit (not the target level) set it: the gain limit, a zero of M_sys, or the unit's Nyquist
    /// frequency reached while the target is still at or above the stop level (its ρ10 lies beyond what the unit samples).
    /// </summary>
    private static (double Stop, double Peak, bool Bound) StopOf(SiemensStyleTarget target, SystemMtf system, double scale)
    {
        double nyquist = system.NyquistLpPerCm, peak = 1.0, prev = 0.0;
        bool Stops(double f)
        {
            double t = target.Mtf(f / scale), m = system.At(f);
            return t < StopLevel || !(m > 0.0) || t / m >= MaxGain;
        }
        for (double f = ScanStepLpPerCm; f <= nyquist; f += ScanStepLpPerCm)
        {
            if (!Stops(f))
            {
                peak = Math.Max(peak, target.Mtf(f / scale) / system.At(f));
                prev = f;
                continue;
            }
            double lo = prev, hi = f;
            for (int i = 0; i < Bisections; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (Stops(mid)) hi = mid;
                else lo = mid;
            }
            // the first stopping point still above the stop level means the gain limit (or a zero of M_sys) stopped A
            bool gainBound = target.Mtf(hi / scale) >= StopLevel;
            return (lo, Math.Max(peak, Math.Min(MaxGain, target.Mtf(lo / scale) / system.At(lo))), gainBound);
        }
        return (nyquist, peak, true); // the target never fell to the stop level below Nyquist: the unit cannot sample its ρ10
    }
}
