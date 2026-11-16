using System.Globalization;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// The modelled blur M_sys of a simulated unit up to the image at the isocentre with a Ram-Lak filter (plan §2.4): the presampling MTF
/// of the detector aperture and the Gaussian focal spot (<see cref="Blur.PresamplingMtf"/>, the analytic sinc × Gaussian the projector's
/// sub-rays are tested against), times the linear interpolations of the rebinning (in γ, onto the interleaved parallel bins Δs) and of
/// the pixel-driven backprojection (in s, on the same bins), each sinc²(Δs·f). Azimuthal blur is zero at the isocentre, where every
/// Siemens-style ρ50 and ρ10 is stated. Frequencies in cycles/mm at the isocentre unless named lp/cm.
/// </summary>
public sealed class SystemMtf
{
    private SystemMtf(FanBeamGeometry geometry, int detectorSubRays, int focalSpotSubRays, double binSpacingMm)
    {
        Geometry = geometry;
        DetectorSubRays = detectorSubRays;
        FocalSpotSubRays = focalSpotSubRays;
        ParallelBinSpacingMm = binSpacingMm;
        ApertureMm = Blur.ApertureAtIsocentreMm(geometry);
        FocalSpotSigmaMm = Blur.FocalSpotSigmaAtIsocentreMm(geometry);
    }

    /// <summary>The blur of <paramref name="geometry"/> (its views, aperture and focal spot) projected with the given sub-ray counts.</summary>
    public static SystemMtf For(FanBeamGeometry geometry, int detectorSubRays, int focalSpotSubRays)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (detectorSubRays < 1 || focalSpotSubRays < 1) throw new ArgumentOutOfRangeException(nameof(detectorSubRays), "Sub-ray counts must be positive.");
        return new SystemMtf(geometry, detectorSubRays, focalSpotSubRays, FanToParallelRebinning.Taps(geometry).BinSpacingMm);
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

    /// <summary>Nyquist frequency of the parallel bins, 1/(2Δs), lp/cm.</summary>
    public double NyquistLpPerCm => FbpKernel.MmPerCm / (2.0 * ParallelBinSpacingMm);

    /// <summary>M_sys at <paramref name="lpPerCm"/> (absolute value used).</summary>
    public double At(double lpPerCm)
    {
        double f = Math.Abs(lpPerCm) / FbpKernel.MmPerCm;
        double interpolation = Sinc(ParallelBinSpacingMm * f);
        interpolation *= interpolation; // one linear interpolation: sinc²
        return Blur.PresamplingMtf(Geometry, f) * interpolation * interpolation; // rebinning and backprojection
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
