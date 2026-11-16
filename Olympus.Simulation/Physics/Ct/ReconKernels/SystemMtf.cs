using System.Globalization;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// The modelled blur M_sys of a simulated unit up to the image at the isocentre with a Ram-Lak filter (plan §2.4): the presampling MTF
/// of the detector aperture and the Gaussian focal spot (<see cref="Blur.PresamplingMtf"/>, the analytic sinc × Gaussian the projector's
/// sub-rays are tested against), times the rebinning's interpolation in γ and the pixel-driven backprojection's linear interpolation in s
/// on the parallel bins Δs. The rebinning reads every bin near the isocentre at the same fraction p between two merged samples
/// (<see cref="FanToParallelTaps.CentreFraction"/>: ½ with the quarter offset), so its transfer is that of a fixed two-point average,
/// |1 − p + p·e^(−2πiΔs·f)| (|cos(πΔs·f)| at p = ½), not the sinc²(Δs·f) of an interpolation at a random offset (which overstated
/// M_sys by 2 % at 4 lp/cm and 22 % at 10 lp/cm on <c>generic-ct-64@1</c>); the backprojection reads each pixel at an offset that
/// changes from view to view, so its transfer is the linear interpolator's sinc²(Δs·f). Azimuthal blur is zero at the isocentre, where
/// every Siemens-style ρ50 and ρ10 is stated. The aliasing of a point exactly on the rotation axis (every view sampled at the same
/// phase) is not part of M_sys: <see cref="KernelCalibrator.WireSinogram"/> sets its wire off the axis for that reason. Frequencies in
/// cycles/mm at the isocentre unless named lp/cm.
/// </summary>
public sealed class SystemMtf
{
    private SystemMtf(FanBeamGeometry geometry, int detectorSubRays, int focalSpotSubRays, double binSpacingMm, double rebinFraction)
    {
        Geometry = geometry;
        DetectorSubRays = detectorSubRays;
        FocalSpotSubRays = focalSpotSubRays;
        ParallelBinSpacingMm = binSpacingMm;
        RebinFraction = rebinFraction;
        ApertureMm = Blur.ApertureAtIsocentreMm(geometry);
        FocalSpotSigmaMm = Blur.FocalSpotSigmaAtIsocentreMm(geometry);
    }

    /// <summary>The blur of <paramref name="geometry"/> (its views, aperture and focal spot) projected with the given sub-ray counts.</summary>
    public static SystemMtf For(FanBeamGeometry geometry, int detectorSubRays, int focalSpotSubRays)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (detectorSubRays < 1 || focalSpotSubRays < 1) throw new ArgumentOutOfRangeException(nameof(detectorSubRays), "Sub-ray counts must be positive.");
        FanToParallelTaps taps = FanToParallelRebinning.Taps(geometry);
        return new SystemMtf(geometry, detectorSubRays, focalSpotSubRays, taps.BinSpacingMm, taps.CentreFraction);
    }

    /// <summary>The fan-beam geometry (views, channels, pitch, aperture, focal spot).</summary>
    public FanBeamGeometry Geometry { get; }

    /// <summary>Sub-rays across each channel's aperture (the recipe's; they sample the box aperture the wire check sees).</summary>
    public int DetectorSubRays { get; }

    /// <summary>Sub-rays across the focal spot.</summary>
    public int FocalSpotSubRays { get; }

    /// <summary>Detector aperture at the isocentre, mm.</summary>
    public double ApertureMm { get; }

    /// <summary>σ of the focal-spot blur at the isocentre, mm.</summary>
    public double FocalSpotSigmaMm { get; }

    /// <summary>Parallel bin spacing Δs after rebinning, mm (0.289 mm on <c>generic-ct-64@1</c>: half the pitch with the quarter offset).</summary>
    public double ParallelBinSpacingMm { get; }

    /// <summary>The rebinner's interpolation fraction p near the isocentre (<see cref="FanToParallelTaps.CentreFraction"/>; ½ on <c>generic-ct-64@1</c>).</summary>
    public double RebinFraction { get; }

    /// <summary>Nyquist frequency of the parallel bins, 1/(2Δs), lp/cm.</summary>
    public double NyquistLpPerCm => FbpKernel.MmPerCm / (2.0 * ParallelBinSpacingMm);

    /// <summary>M_sys at <paramref name="lpPerCm"/> (absolute value used).</summary>
    public double At(double lpPerCm)
    {
        double f = Math.Abs(lpPerCm) / FbpKernel.MmPerCm, ds = ParallelBinSpacingMm, p = RebinFraction;
        double backprojection = Sinc(ds * f);
        backprojection *= backprojection; // linear interpolation at an offset that changes with the view: sinc²
        double rebinning = Math.Sqrt(Math.Max(0.0, 1.0 - 2.0 * p * (1.0 - p) * (1.0 - Math.Cos(2.0 * Math.PI * ds * f)))); // a fixed two-point average
        return Blur.PresamplingMtf(Geometry, f) * rebinning * backprojection;
    }

    /// <summary>Stage-key text: every parameter that changes M_sys or the wire check (geometry, aperture, focal spot, views, offset, bins, sub-rays).</summary>
    public string KeyText()
    {
        FanBeamGeometry g = Geometry;
        return string.Create(CultureInfo.InvariantCulture,
            $"sid={g.SourceToIsocentreMm:R};sdd={g.SourceToDetectorMm:R};channels={g.Channels};pitch={g.ChannelPitchRad:R};aperture={g.DetectorApertureRad:R};"
            + $"quarter={g.QuarterDetectorOffset};views={g.ViewsPerRotation};focal={g.FocalSpotFwhmMm:R};bins={ParallelBinSpacingMm:R};"
            + $"subRays={DetectorSubRays}x{FocalSpotSubRays}");
    }

    private static double Sinc(double x) => x == 0.0 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);
}
