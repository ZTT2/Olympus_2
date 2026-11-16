using System.Globalization;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// Calibrates a Siemens-style kernel to a simulated unit (plan step 5.7c2, §2.4): the filter is the kernel's target image MTF divided
/// by the unit's modelled blur (<see cref="SystemMtf"/>), so a reconstructed wire at the isocentre reaches the target ρ50 on every unit
/// that can reach it.
/// <list type="number">
/// <item><b>Analytic step.</b> A(f) = T(f)/M_sys(f) up to f_s, the first frequency where T &lt; <see cref="StopLevel"/> or A reaches
/// <see cref="MaxGain"/>; above it T(f)/M_sys(f_s) tapered (<see cref="KernelCalibration"/>).</item>
/// <item><b>Reachability</b> (decided on the analytic target): the kernel is limited when the gain limit binds before T falls to
/// <see cref="StopLevel"/>, or when its target ρ10 exceeds <see cref="MaxTargetRho10LpPerCm"/>; it then runs at the largest frequency
/// scale k of its target that meets both (bisection).</item>
/// <item><b>Wire check.</b> A noise-free <see cref="WireDiameterMm"/> wire at the isocentre is projected with the unit's sub-rays,
/// rebinned, filtered and backprojected on a <see cref="WirePixelMm"/> grid; its MTF (<see cref="Mtf.Wire"/>) gives the reached ρ50. When
/// that is off the aim by more than <see cref="WireTolerance"/>, k is corrected by a secant step and the wire measured again, at most
/// <see cref="MaxWireMeasurements"/> wire images in all.</item>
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

    /// <summary>Pixel size of the wire image, mm (plan §2.4 step 2: a 0.1 mm grid; Nyquist 50 lp/cm).</summary>
    public const double WirePixelMm = 0.1;

    /// <summary>Matrix of the wire image (plan §2.4 step 5: a 256² wire check).</summary>
    public const int WireMatrix = 256;

    /// <summary>Radius of the wire's PSF region, mm (its background ring to 1.5× stays inside the 25.6 mm image).</summary>
    public const double WireRoiRadiusMm = 8.0;

    /// <summary>Zero padding of the wire's FFT (0.2 lp/cm frequency samples; ρ50 is interpolated between them).</summary>
    public const int WireZeroPadFactor = 2;

    /// <summary>The calibrator's version, part of every calibration key: bump when the method changes.</summary>
    public const string Version = "kernel-calibrator@1";

    /// <summary>Frequency step of the analytic scans, lp/cm (then refined by bisection).</summary>
    private const double ScanStepLpPerCm = 0.005;

    private const int Bisections = 50;

    /// <summary>The smallest frequency scale searched for a limited kernel (no unit in use needs less).</summary>
    private const double MinScale = 0.05;

    /// <summary>Attenuation of the wire, 1/mm (any value: the check is linear and the MTF normalised).</summary>
    private const double WireMuPerMm = 1.0;

    /// <summary>Wire projection: points across the box aperture (0.018 mm apart at the isocentre on the generic unit's 0.577 mm).</summary>
    public const int WireApertureSamples = 32;

    /// <summary>Wire projection: points across the focal spot (0.24 σ apart, 0.03 mm at the isocentre on the generic unit).</summary>
    public const int WireFocalSamples = 33;

    /// <summary>Wire projection: the focal spot is sampled over ± this many σ (the Gaussian's weight beyond is 6e-5).</summary>
    public const double WireFocalHalfRangeSigma = 4.0;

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
        double lo = MinScale, hi = 1.0;
        if (IsLimited(target, system, lo))
            throw new InvalidOperationException($"{kernel.Name}: this unit cannot make even {MinScale} of the kernel's target (gain limit {MaxGain}).");
        for (int i = 0; i < Bisections; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (IsLimited(target, system, mid)) hi = mid;
            else lo = mid;
        }
        return Build(kernel, target, system, lo, true, lo * target.Rho50LpPerCm, k);
    }

    /// <summary>
    /// The full calibration: <see cref="Analytic"/>, then the wire check with up to two secant corrections of the frequency scale.
    /// Reports 0–1 to <paramref name="progress"/>; uses at most <paramref name="maxThreads"/> threads (0 = all).
    /// </summary>
    public static KernelCalibration Calibrate(SiemensStyleKernel kernel, SystemMtf system, string? key = null, int maxThreads = 0,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        KernelCalibration analytic = Analytic(kernel, system, key);
        SiemensStyleTarget target = SiemensStyleKernels.Target(kernel.Kernel, kernel.Table);
        double aim = analytic.AimRho50LpPerCm;
        ParallelSinogram wire = FanToParallelRebinning.Rebin(WireSinogram(system), system.Geometry, maxThreads, cancellationToken);
        progress?.Report(1.0 / (MaxWireMeasurements + 1));

        var tried = new List<(double Scale, double Rho50, double Rho10)>();
        double scale = analytic.FrequencyScale;
        for (int n = 0; n < MaxWireMeasurements; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            KernelCalibration trial = Build(kernel, target, system, scale, analytic.Limited, aim, analytic.Key);
            MtfCurve curve = WireMtf(wire, trial, maxThreads, cancellationToken);
            tried.Add((scale, curve.FrequencyAt(SiemensStyleTarget.HalfLevel), curve.FrequencyAt(SiemensStyleTarget.TenthLevel)));
            progress?.Report((n + 2.0) / (MaxWireMeasurements + 1));
            double measured = tried[^1].Rho50;
            if (!double.IsFinite(measured) || Math.Abs(measured / aim - 1.0) <= WireTolerance) break;
            scale = tried.Count == 1
                ? scale * aim / measured
                : tried[^1].Scale + (aim - measured) * (tried[^1].Scale - tried[^2].Scale) / (measured - tried[^2].Rho50);
            if (!(scale > 0) || !double.IsFinite(scale)) break;
        }
        var best = tried.Where(t => double.IsFinite(t.Rho50)).DefaultIfEmpty(tried[0]).MinBy(t => Math.Abs(t.Rho50 - aim));
        progress?.Report(1.0);
        (double stop, double peak, _) = StopOf(target, system, best.Scale);
        return new KernelCalibration(kernel, target, system, best.Scale, stop, peak, analytic.Limited, aim, analytic.Key)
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

    /// <summary>The MTF of the noise-free wire image filtered with <paramref name="window"/> (lp/cm).</summary>
    public static MtfCurve WireMtf(ParallelSinogram wire, IKernelWindow window, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ParallelSinogram filtered = RampFilter.Apply(wire, window, maxThreads, cancellationToken);
        var grid = new ReconstructionGrid(WireMatrix, WirePixelMm);
        float[] image = PixelDrivenBackprojection.Backproject(filtered, grid, maxThreads, null, cancellationToken);
        double centre = (WireMatrix - 1) / 2.0;
        return Mtf.Wire(image, WireMatrix, WirePixelMm, centre, centre, WireRoiRadiusMm, WireDiameterMm, WireZeroPadFactor);
    }

    /// <summary>
    /// The fan-beam line integrals of the <see cref="WireDiameterMm"/> wire at the isocentre through the unit's continuous box aperture
    /// and Gaussian focal spot: a fine midpoint rule, <see cref="WireApertureSamples"/> points across the aperture times
    /// <see cref="WireFocalSamples"/> Gaussian-weighted points over ±<see cref="WireFocalHalfRangeSigma"/> σ of the focal spot, all closer
    /// together at the isocentre than the wire is wide. (The projector's few sub-rays, 0.12–0.19 mm apart at the isocentre, alias a
    /// 0.1 mm wire: the wire falls between them and its MTF reads far below the unit's, which no kernel should be calibrated to; on extended
    /// objects they match the continuous blur, AnalyticProjectorMtfPhysicsTests.) Line integrals are averaged, the wire being thin. The wire sits
    /// on the rotation axis, so every view is the same.
    /// </summary>
    public static Sinogram WireSinogram(SystemMtf system)
    {
        ArgumentNullException.ThrowIfNull(system);
        FanBeamGeometry g = system.Geometry;
        double r = WireDiameterMm / 2.0, sigma = g.FocalSpotFwhmMm / SubRayPattern.FwhmPerSigma;
        var focalOffsets = new double[WireFocalSamples];
        var focalWeights = new double[WireFocalSamples];
        for (int f = 0; f < WireFocalSamples; f++)
        {
            double x = ((f + 0.5) / WireFocalSamples * 2.0 - 1.0) * WireFocalHalfRangeSigma;
            focalOffsets[f] = x * sigma;
            focalWeights[f] = Math.Exp(-0.5 * x * x);
        }
        double focalSum = focalWeights.Sum();
        var profile = new float[g.Channels];
        for (int c = 0; c < g.Channels; c++)
        {
            double sum = 0.0, gamma = g.ChannelAngleRad(c);
            if (Math.Abs(g.SourceToIsocentreMm * Math.Sin(gamma)) > r + g.SourceToIsocentreMm * g.DetectorApertureRad + WireFocalHalfRangeSigma * sigma)
                continue; // no ray of this channel reaches the wire
            for (int f = 0; f < WireFocalSamples; f++)
            {
                Vec3 from = g.SourcePosition(0, 0.0, focalOffsets[f]);
                for (int d = 0; d < WireApertureSamples; d++)
                {
                    double offset = ((d + 0.5) / WireApertureSamples - 0.5) * g.DetectorApertureRad;
                    Vec3 to = g.DetectorPoint(0, gamma + offset, 0.0);
                    (Ray ray, _) = FanBeamGeometry.RayBetween(from, to);
                    double cross = ray.Origin.X * ray.Direction.Y - ray.Origin.Y * ray.Direction.X, q = r * r - cross * cross;
                    if (q > 0.0) sum += focalWeights[f] / focalSum / WireApertureSamples * 2.0 * Math.Sqrt(q) * WireMuPerMm;
                }
            }
            profile[c] = (float)sum;
        }
        var sino = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
        for (int v = 0; v < g.ViewsPerRotation; v++) Array.Copy(profile, 0, sino.Values, sino.Index(0, v, 0), g.Channels);
        return sino;
    }

    /// <summary>"Br40: f_s 6.12, peak 1.18, limited no" style summary for logs and reports (invariant culture).</summary>
    public static string Describe(KernelCalibration c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return string.Create(CultureInfo.InvariantCulture,
            $"{c.Kernel.Kernel.ShortName}: target rho50 {c.TargetRho50LpPerCm:0.000}, aim {c.AimRho50LpPerCm:0.000}, analytic reached {c.ReachedRho50LpPerCm:0.000}/{c.ReachedRho10LpPerCm:0.000}, "
            + $"wire {c.WireRho50LpPerCm:0.000}/{c.WireRho10LpPerCm:0.000} ({c.WireMeasurements} images), k {c.FrequencyScale:0.0000}, c {c.CutoffLpPerCm:0.000}, "
            + $"f_s {c.StopLpPerCm:0.000}, peak {c.PeakGain:0.000}, limited {(c.Limited ? "yes" : "no")}");
    }

    private static KernelCalibration Build(SiemensStyleKernel kernel, SiemensStyleTarget target, SystemMtf system, double scale, bool limited, double aim, string key)
    {
        (double stop, double peak, _) = StopOf(target, system, scale);
        return new KernelCalibration(kernel, target, system, scale, stop, peak, limited, aim, key);
    }

    /// <summary>Limited at scale <paramref name="scale"/>: the gain limit binds before the target falls to the stop level, or the scaled target's ρ10 is too high.</summary>
    private static bool IsLimited(SiemensStyleTarget target, SystemMtf system, double scale) =>
        StopOf(target, system, scale).GainBound || scale * target.Rho10LpPerCm > MaxTargetRho10LpPerCm;

    /// <summary>f_s, the peak gain below it and whether the gain limit (not the target level) set it.</summary>
    private static (double Stop, double Peak, bool GainBound) StopOf(SiemensStyleTarget target, SystemMtf system, double scale)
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
        return (nyquist, peak, false);
    }
}
