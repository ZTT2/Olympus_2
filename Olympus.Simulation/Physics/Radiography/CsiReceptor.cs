using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// The image receptor's energy response: what a photon of energy E arriving at the receptor leaves in the CsI layer (keV), after any
/// layers in front of the scintillator (table top, panel cover). Interaction probability 1 − exp(−μ t) at normal incidence, times the
/// fraction of the interaction energy kept locally, μen/μ (NISTIR 5632 via the shipped cross-section tables), which accounts on average
/// for Cs and I K-fluorescence escaping the layer. Light gain is a constant and drops out of the processed image; the Swank factor scales
/// the noise (<see cref="SwankFactor"/>).
/// </summary>
public sealed class CsiReceptor
{
    /// <summary>Cs and I mass fractions of CsI (atomic masses 132.905 and 126.904 g/mol).</summary>
    public static IReadOnlyDictionary<int, double> CsiMassFractions { get; } = new Dictionary<int, double>
    {
        [55] = 132.905 / (132.905 + 126.904),
        [53] = 126.904 / (132.905 + 126.904),
    };

    /// <summary>Lowest energy of the cross-section tables, keV; photons below it leave nothing.</summary>
    public const double MinKeV = 1.0;

    private readonly double _thicknessCm;
    private readonly double _density;
    private readonly IReadOnlyList<(PhantomMaterial Material, double ThicknessMm)> _front;
    private readonly CrossSectionTables _tables = CrossSectionTables.Load();

    /// <summary>A receptor of <paramref name="thicknessMm"/> of CsI at <paramref name="densityGPerCm3"/> behind <paramref name="front"/> layers.</summary>
    public CsiReceptor(double thicknessMm, double densityGPerCm3, double swankFactor, IReadOnlyList<(PhantomMaterial Material, double ThicknessMm)>? front = null)
    {
        if (!(thicknessMm > 0) || !(densityGPerCm3 > 0)) throw new ArgumentOutOfRangeException(nameof(thicknessMm), "Thickness and density must be positive.");
        if (!(swankFactor > 0 && swankFactor <= 1)) throw new ArgumentOutOfRangeException(nameof(swankFactor), swankFactor, "The Swank factor is in (0, 1].");
        _thicknessCm = thicknessMm / 10.0;
        _density = densityGPerCm3;
        SwankFactor = swankFactor;
        _front = front ?? [];
    }

    /// <summary>The DRX Plus 3543C-like panel of <see cref="DxReference"/>, behind <paramref name="front"/> layers.</summary>
    public static CsiReceptor Reference(IReadOnlyList<(PhantomMaterial Material, double ThicknessMm)>? front = null) =>
        new(DxReference.CsiThicknessMm.Value, DxReference.CsiDensity.Value, DxReference.CsiSwank.Value, front);

    /// <summary>Swank factor I = M1²/(M0·M2) of the light output: the quantum noise variance is divided by it.</summary>
    public double SwankFactor { get; }

    /// <summary>Fraction of photons of <paramref name="keV"/> interacting in the CsI (front layers not included).</summary>
    public double Interaction(double keV) =>
        1.0 - Math.Exp(-MaterialMixing.MassAttenuation(CsiMassFractions, keV, _tables) * _density * _thicknessCm);

    /// <summary>Transmission of the front layers at <paramref name="keV"/>.</summary>
    public double FrontTransmission(double keV)
    {
        double t = 1.0;
        foreach ((PhantomMaterial m, double mm) in _front) t *= Math.Exp(-MaterialMixing.LinearAttenuationPerCm(m, keV) * mm / 10.0);
        return t;
    }

    /// <summary>Mean energy (keV) a photon of <paramref name="keV"/> arriving at the receptor leaves in the CsI.</summary>
    public double AbsorbedKeV(double keV)
    {
        if (!(keV >= MinKeV)) return 0.0; // below the cross-section tables (the transport's response table starts at 0 keV)
        double mu = MaterialMixing.MassAttenuation(CsiMassFractions, keV, _tables);
        double muEn = MaterialMixing.MassEnergyAbsorption(CsiMassFractions, keV, _tables);
        return FrontTransmission(keV) * keV * Interaction(keV) * (muEn / mu);
    }
}
