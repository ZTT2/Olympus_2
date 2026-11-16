namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The analytic presampling blur of the projector, referred to the isocentre. The blur itself is made by the projector's sub-rays
/// (<see cref="SubRayPattern"/>): a box detector aperture of width a = SID·Δγ_a (the unit's apertureMm at the isocentre, by default the
/// channel pitch SID·Δγ) and a Gaussian focal spot of FWHM F in the scan plane, which at the isocentre blurs with σ = (F/2.355)·(SDD − SID)/SDD
/// (an object at the isocentre is magnified SDD/SID; the focal spot's shadow by (SDD − SID)/SID, so referred back to the isocentre
/// σ_F·(SDD − SID)/SDD). The presampling MTF is the product sinc(a·f)·exp(−2π²σ²f²) (f in cycles/mm at the isocentre);
/// AnalyticProjectorMtfPhysicsTests checks the projector against it. The reconstructed MTF adds the interpolations of the rebinning and
/// backprojection and the kernel's window.
/// </summary>
public static class Blur
{
    /// <summary>Detector aperture at the isocentre, mm.</summary>
    public static double ApertureAtIsocentreMm(FanBeamGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return geometry.SourceToIsocentreMm * geometry.DetectorApertureRad;
    }

    /// <summary>σ of the focal-spot blur at the isocentre, mm.</summary>
    public static double FocalSpotSigmaAtIsocentreMm(FanBeamGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return geometry.FocalSpotFwhmMm / SubRayPattern.FwhmPerSigma * (geometry.SourceToDetectorMm - geometry.SourceToIsocentreMm) / geometry.SourceToDetectorMm;
    }

    /// <summary>The presampling MTF sinc(a·f)·exp(−2π²σ²f²) at <paramref name="cyclesPerMm"/> (at the isocentre).</summary>
    public static double PresamplingMtf(FanBeamGeometry geometry, double cyclesPerMm)
    {
        double a = ApertureAtIsocentreMm(geometry), sigma = FocalSpotSigmaAtIsocentreMm(geometry);
        double x = Math.PI * a * cyclesPerMm;
        double sinc = x == 0.0 ? 1.0 : Math.Sin(x) / x;
        return Math.Abs(sinc) * Math.Exp(-2.0 * Math.PI * Math.PI * sigma * sigma * cyclesPerMm * cyclesPerMm);
    }
}
