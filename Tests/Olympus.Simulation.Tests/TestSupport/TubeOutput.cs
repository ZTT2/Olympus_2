using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>Tube output of a spectrum in absolute units.</summary>
public static class TubeOutput
{
    /// <summary>keV/g to mGy: 1.602176634e-16 J/keV × 1000 g/kg × 1000 mGy/Gy (the elementary charge is exact in the SI).</summary>
    public const double KevPerGramToMilliGray = 1.602176634e-10;

    /// <summary>
    /// Air kerma per mAs at 1 m (mGy) of a spectrum in SpekPy units (photons/cm²/keV/mAs at 100 cm, 1 keV bins): Σ φ E (μen/ρ)_air.
    /// </summary>
    public static double AirKermaMilliGrayPerMasAt1m(XraySpectrum spectrum)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        return spectrum.AirKerma() * KevPerGramToMilliGray;
    }
}
