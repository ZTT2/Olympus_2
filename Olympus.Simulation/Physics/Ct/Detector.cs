using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The response of an energy-integrating detector to one incident photon of energy E (keV): the absorption efficiency A_Q, and the
/// first and second moments M1 (keV) and M2 (keV²) of the energy it deposits (0 when it is not absorbed). The signal of a beam is
/// Σ φ(E)·M1(E); its variance Σ φ(E)·M2(E) (compound Poisson), so the number of noise-equivalent quanta is (Σ φ M1)² / Σ φ M2.
/// </summary>
/// <param name="EnergyKeV">Photon energy, keV.</param>
/// <param name="AbsorptionEfficiency">A_Q = 1 − exp(−μ·thickness).</param>
/// <param name="FirstMomentKeV">M1 = A_Q·(E − p_esc·E_K), keV per incident photon.</param>
/// <param name="SecondMomentKeV2">M2 = A_Q·((1 − p_esc)·E² + p_esc·(E − E_K)²) / optical Swank factor, keV² per incident photon.</param>
/// <param name="KEscapeProbability">p_esc: probability that an absorbed photon's K fluorescence escapes.</param>
public readonly record struct DetectorPhotonResponse(double EnergyKeV, double AbsorptionEfficiency, double FirstMomentKeV, double SecondMomentKeV2,
    double KEscapeProbability)
{
    /// <summary>Swank factor of the absorbed photons, M1² / (A_Q·M2) (1 when nothing is absorbed).</summary>
    public double SwankFactor => AbsorptionEfficiency > 0.0 ? FirstMomentKeV * FirstMomentKeV / (AbsorptionEfficiency * SecondMomentKeV2) : 1.0;
}

/// <summary>
/// An energy-integrating scintillator detector (GOS-like): a slab of the scintillator (composition, density, thickness) behind the
/// anti-scatter grid. A photon is absorbed with A_Q(E) = 1 − exp(−μ(E)·t) (XCOM total μ). It deposits its whole energy, except that
/// after a photoelectric absorption in the K shell of the fluorescent element (P_K = (J − 1)/J, J the XCOM K-edge jump ratio) the
/// element emits a K x-ray of <see cref="KFluorescenceKeV"/> with probability ω_K, which escapes through the front or back face with
/// probability ½E₂(μ_K z) + ½E₂(μ_K (t − z)) for emission at depth z (isotropic emission into a laterally infinite slab; E₂ the
/// exponential integral of order 2), averaged over the depth of the absorption. This K escape gives the energy-dependent Swank factor
/// (1 below the K edge, about 0.9 above it for 1.4 mm GOS); an optical Swank factor <see cref="OpticalSwankFactor"/> multiplies it.
/// Compton and coherent interactions are counted as fully absorbed locally (their scattered photons are not followed), and lateral
/// escape into neighbouring channels (cross-talk) is not modelled.
/// </summary>
public sealed record EnergyIntegratingDetector
{
    /// <summary>
    /// Density of Gd₂O₂S, g/cm³. BELIEF (widely quoted literature value for the ceramic; the primary source was not checked in this
    /// build): replace with a cited value when one is at hand.
    /// </summary>
    public const double GosDensityGPerCm3 = 7.34;

    /// <summary>Generic scintillator thickness, mm. ASSUMED: a typical CT GOS ceramic thickness, not a sourced design.</summary>
    public const double GenericThicknessMm = 1.4;

    /// <summary>Gadolinium.</summary>
    public const int GadoliniumZ = 64;

    /// <summary>Gd Kα1 energy, keV (BELIEF: X-ray Data Booklet, LBNL, Table 1-2: 42.996 keV); stands for the whole K emission.</summary>
    public const double GadoliniumKAlpha1KeV = 42.996;

    /// <summary>Gd K-shell fluorescence yield (BELIEF: Krause, J. Phys. Chem. Ref. Data 8 (1979) 307: 0.932).</summary>
    public const double GadoliniumKFluorescenceYield = 0.932;

    /// <summary>
    /// Generic electronic noise σ, counts (noise-equivalent quanta of the signal scale, see <see cref="QuantumNoise"/>). ASSUMED: of
    /// the order of a few quanta per reading, typical of a modern CT data-acquisition system; not a sourced value.
    /// </summary>
    public const double GenericElectronicNoiseCounts = 2.0;

    private const int OxygenZ = 8, SulphurZ = 16;
    private const int DepthSteps = 400;
    private const double MmPerCm = 10.0;
    private const double BelowEdgeKeV = 1e-6;

    /// <summary>Detector name.</summary>
    public required string Name { get; init; }

    /// <summary>Scintillator mass fractions (Z → w).</summary>
    public required IReadOnlyDictionary<int, double> MassFractions { get; init; }

    /// <summary>Scintillator density, g/cm³.</summary>
    public required double DensityGPerCm3 { get; init; }

    /// <summary>Scintillator thickness along the beam, mm.</summary>
    public required double ThicknessMm { get; init; }

    /// <summary>Atomic number of the element whose K fluorescence can escape.</summary>
    public int FluorescentZ { get; init; } = GadoliniumZ;

    /// <summary>Energy of the escaping K x-ray, keV.</summary>
    public double KFluorescenceKeV { get; init; } = GadoliniumKAlpha1KeV;

    /// <summary>K-shell fluorescence yield ω_K of <see cref="FluorescentZ"/>.</summary>
    public double KFluorescenceYield { get; init; } = GadoliniumKFluorescenceYield;

    /// <summary>Optical Swank factor (light-yield spread), multiplies the K-escape one. 1 = not modelled (no sourced CT value; IAEA §7 gives 0.5–1.0 for screens).</summary>
    public double OpticalSwankFactor { get; init; } = 1.0;

    /// <summary>Electronic noise σ in counts (noise-equivalent quanta of the signal scale); 0 = none.</summary>
    public double ElectronicNoiseSigmaCounts { get; init; } = GenericElectronicNoiseCounts;

    /// <summary>The generic GOS (Gd₂O₂S) detector: <see cref="GenericThicknessMm"/> at <see cref="GosDensityGPerCm3"/>.</summary>
    public static EnergyIntegratingDetector GenericGos { get; } = new()
    {
        Name = "generic-gos",
        MassFractions = Stoichiometry.MassFractions((GadoliniumZ, 2), (OxygenZ, 2), (SulphurZ, 1)),
        DensityGPerCm3 = GosDensityGPerCm3,
        ThicknessMm = GenericThicknessMm,
    };

    /// <summary>A short text of every parameter (for cache keys).</summary>
    public string Description => FormattableString.Invariant(
        $"{Name}:rho={DensityGPerCm3:R}:t={ThicknessMm:R}:Z={FluorescentZ}:EK={KFluorescenceKeV:R}:wK={KFluorescenceYield:R}:opt={OpticalSwankFactor:R}:")
        + string.Join(",", MassFractions.OrderBy(p => p.Key).Select(p => FormattableString.Invariant($"{p.Key}:{p.Value:R}")));

    /// <summary>The response to one photon of <paramref name="keV"/> (see the type).</summary>
    public DetectorPhotonResponse Response(double keV)
    {
        if (!(keV > 0.0)) throw new ArgumentOutOfRangeException(nameof(keV), keV, "Photon energy must be positive (keV).");
        CrossSectionTables tables = CrossSectionTables.Load();
        double mu = MaterialMixing.MassAttenuation(MassFractions, keV, tables) * DensityGPerCm3 / MmPerCm; // 1/mm
        double t = ThicknessMm, aq = 1.0 - Math.Exp(-mu * t);
        double escape = 0.0;
        if (MassFractions.TryGetValue(FluorescentZ, out double wz) && keV > KEdgeKeV(tables) && keV > KFluorescenceKeV)
        {
            ElementCrossSections el = tables.Element(FluorescentZ);
            double edge = KEdgeKeV(tables);
            double jump = el.MuOverRho(edge, PhotonProcess.Photoelectric) / el.MuOverRho(edge - BelowEdgeKeV, PhotonProcess.Photoelectric);
            double kShare = wz * el.MuOverRho(keV, PhotonProcess.Photoelectric) * (jump - 1.0) / jump / MaterialMixing.MassAttenuation(MassFractions, keV, tables);
            double muK = MaterialMixing.MassAttenuation(MassFractions, KFluorescenceKeV, tables) * DensityGPerCm3 / MmPerCm;
            escape = kShare * KFluorescenceYield * MeanEscape(mu, muK, t, aq);
        }
        double e = keV, ek = KFluorescenceKeV;
        double m1 = aq * (e - escape * ek);
        double m2 = aq * ((1.0 - escape) * e * e + escape * (e - ek) * (e - ek)) / OpticalSwankFactor;
        return new DetectorPhotonResponse(keV, aq, m1, m2, escape);
    }

    private double KEdgeKeV(CrossSectionTables tables) =>
        tables.Element(FluorescentZ).Edges.FirstOrDefault(x => x.Shell == "K") is { EnergyKeV: > 0 } k ? k.EnergyKeV : double.PositiveInfinity;

    /// <summary>Escape probability of an isotropic K x-ray averaged over the absorption depth: (1/A_Q)∫ μ e^(−μz) ½[E₂(μ_K z) + E₂(μ_K(t − z))] dz.</summary>
    private static double MeanEscape(double mu, double muK, double t, double aq)
    {
        double sum = 0.0, dz = t / DepthSteps;
        for (int i = 0; i < DepthSteps; i++)
        {
            double z = (i + 0.5) * dz;
            sum += mu * Math.Exp(-mu * z) * 0.5 * (ExponentialIntegral.E2(muK * z) + ExponentialIntegral.E2(muK * (t - z))) * dz;
        }
        return aq > 0.0 ? sum / aq : 0.0;
    }
}

/// <summary>Exponential integrals E₁ and E₂ (series below 1, Lentz continued fraction above; Numerical Recipes §6.3).</summary>
public static class ExponentialIntegral
{
    private const double EulerGamma = 0.5772156649015329;
    private const double Epsilon = 1e-15;
    private const int MaxIterations = 200;

    /// <summary>E₁(x) = ∫₁^∞ e^(−xt)/t dt for x &gt; 0.</summary>
    public static double E1(double x)
    {
        if (!(x > 0.0)) throw new ArgumentOutOfRangeException(nameof(x), x, "E1 needs x > 0.");
        if (x <= 1.0)
        {
            double sum = 0.0, term = 1.0;
            for (int k = 1; k <= MaxIterations; k++)
            {
                term *= -x / k;
                double add = -term / k;
                sum += add;
                if (Math.Abs(add) < Epsilon * Math.Abs(sum)) break;
            }
            return -EulerGamma - Math.Log(x) + sum;
        }
        // Continued fraction for E_n with n = 1 (modified Lentz).
        double b = x + 1.0, c = 1.0 / double.Epsilon, d = 1.0 / b, h = d;
        for (int i = 1; i <= MaxIterations; i++)
        {
            double an = -(double)i * i;
            b += 2.0;
            d = 1.0 / (an * d + b);
            c = b + an / c;
            double del = c * d;
            h *= del;
            if (Math.Abs(del - 1.0) < Epsilon) break;
        }
        return h * Math.Exp(-x);
    }

    /// <summary>E₂(x) = e^(−x) − x·E₁(x) for x &gt; 0; E₂(0) = 1.</summary>
    public static double E2(double x) => x <= 0.0 ? 1.0 : Math.Exp(-x) - x * E1(x);
}
