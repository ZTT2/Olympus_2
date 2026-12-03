using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>The tube settings of one radiograph that shape its spectrum: tube voltage, anode angle and total filtration.</summary>
/// <param name="Kvp">Tube voltage, kV (40-150).</param>
/// <param name="AnodeAngleDeg">Anode (target) angle, degrees (7-16; between tabulated angles the spectra are interpolated).</param>
/// <param name="FiltrationAlMm">Total aluminium filtration (inherent tube + collimator + added), mm.</param>
/// <param name="FiltrationCuMm">Added copper, mm.</param>
public sealed record TubeTechnique(double Kvp, double AnodeAngleDeg, double FiltrationAlMm, double FiltrationCuMm = 0.0);

/// <summary>
/// The x-ray beam of a radiographic tube in absolute units: SpekPy 2.5.4 tungsten spectra (photons/cm²/keV/mAs at 100 cm,
/// <see cref="TungstenSpectra"/>) after the technique's filtration, expressed per mm² at 1 m per mAs, and the free-in-air kerma they give
/// (NISTIR 5632 μen/ρ of dry air). Air between the focal spot and a point is not in the spectrum: callers attenuate by the air path.
/// </summary>
public static class TubeBeam
{
    /// <summary>mm² per cm².</summary>
    private const double Mm2PerCm2 = 100.0;

    /// <summary>J per keV.</summary>
    private const double JoulePerKeV = 1.602176634e-16;

    /// <summary>The filtered spectrum: photons per mm² per 1 keV bin per mAs at 1 m from the focal spot (no air).</summary>
    public static XraySpectrum PerMasAt1m(TubeTechnique t)
    {
        ArgumentNullException.ThrowIfNull(t);
        XraySpectrum s = Unfiltered(t.Kvp, t.AnodeAngleDeg);
        if (t.FiltrationAlMm > 0) s = s.Filter(FilterMaterials.Aluminium, t.FiltrationAlMm);
        if (t.FiltrationCuMm > 0) s = s.Filter(FilterMaterials.Copper, t.FiltrationCuMm);
        return s.Scale(1.0 / Mm2PerCm2);
    }

    /// <summary>
    /// The unfiltered spectrum at any anode angle within the tables: the two neighbouring tabulated angles, interpolated bin by bin
    /// (linear in angle). An angle in the table is returned as it is.
    /// </summary>
    public static XraySpectrum Unfiltered(double kvp, double anodeAngleDeg)
    {
        IReadOnlyList<int> angles = TungstenSpectra.AnodeAnglesDeg;
        if (!(anodeAngleDeg >= angles[0] && anodeAngleDeg <= angles[^1]))
            throw new ArgumentOutOfRangeException(nameof(anodeAngleDeg), anodeAngleDeg, $"Anode angle must be within {angles[0]}-{angles[^1]}°.");
        int hi = 0;
        while (angles[hi] < anodeAngleDeg) hi++;
        if (angles[hi] == anodeAngleDeg) return TungstenSpectra.Unfiltered(kvp, angles[hi]);
        int lo = hi - 1;
        double f = (anodeAngleDeg - angles[lo]) / (angles[hi] - angles[lo]);
        XraySpectrum a = TungstenSpectra.Unfiltered(kvp, angles[lo]), b = TungstenSpectra.Unfiltered(kvp, angles[hi]);
        var fluence = new double[a.Fluence.Count];
        for (int i = 0; i < fluence.Length; i++) fluence[i] = (1 - f) * a.Fluence[i] + f * b.Fluence[i];
        return new XraySpectrum(a.EnergiesKeV, fluence);
    }

    /// <summary>
    /// Free-in-air kerma (µGy) of a spectrum given as photons per mm² per bin: K = Σ Φ(E) · E · (μen/ρ)_air(E). A spectrum from
    /// <see cref="PerMasAt1m"/> gives µGy per mAs at 1 m (before the air on the way).
    /// </summary>
    public static double AirKermaMicroGray(XraySpectrum perMm2)
    {
        ArgumentNullException.ThrowIfNull(perMm2);
        CrossSectionTables tables = CrossSectionTables.Load();
        double keVPerGram = 0.0;
        for (int i = 0; i < perMm2.EnergiesKeV.Count; i++)
        {
            double phi = perMm2.Fluence[i];
            if (phi <= 0) continue;
            double e = perMm2.EnergiesKeV[i];
            keVPerGram += phi * Mm2PerCm2 * e * MaterialMixing.MassEnergyAbsorption(BuiltInMaterials.Air.MassFractions, e, tables);
        }
        return keVPerGram * JoulePerKeV * 1000.0 * 1e6; // keV/g → J/kg (Gy) → µGy
    }

    /// <summary>The spectrum after <paramref name="pathMm"/> of dry air (narrow beam).</summary>
    public static XraySpectrum ThroughAir(XraySpectrum s, double pathMm) => pathMm > 0 ? s.Filter(BuiltInMaterials.Air, pathMm) : s;
}
