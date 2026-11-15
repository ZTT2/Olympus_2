using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Materials;

/// <summary>
/// Mixing rules for phantom materials (pure functions). X-ray: mass-weighted sums of element coefficients (Bragg additivity) and
/// electron density. MR partial volume: signals add by volume fraction; in a homogeneous mixture relaxation rates (1/T) average.
/// Ultrasound: along a path travel times add, so 1/c averages.
/// </summary>
public static class MaterialMixing
{
    /// <summary>Avogadro constant, 1/mol (CODATA 2018, exact since the 2019 SI; <see cref="SourceId.Codata2018"/>).</summary>
    public const double AvogadroPerMol = 6.02214076e23;

    /// <summary>Allowed deviation of a set of fractions from 1.</summary>
    public const double FractionSumTolerance = 1e-6;

    /// <summary>Mass attenuation coefficient with coherent scattering, cm²/g: Σ wᵢ (μ/ρ)ᵢ.</summary>
    public static double MassAttenuation(IReadOnlyDictionary<int, double> massFractions, double keV, CrossSectionTables tables) =>
        massFractions.Sum(p => p.Value * tables.Element(p.Key).Total(keV));

    /// <summary>Partial mass attenuation coefficient for one process, cm²/g: Σ wᵢ (μ/ρ)ᵢ,process.</summary>
    public static double MassAttenuation(IReadOnlyDictionary<int, double> massFractions, double keV, PhotonProcess process, CrossSectionTables tables) =>
        massFractions.Sum(p => p.Value * tables.Element(p.Key).MuOverRho(keV, process));

    /// <summary>Mass energy-absorption coefficient, cm²/g: Σ wᵢ (μen/ρ)ᵢ; throws if an element has no μen/ρ table.</summary>
    public static double MassEnergyAbsorption(IReadOnlyDictionary<int, double> massFractions, double keV, CrossSectionTables tables) =>
        massFractions.Sum(p => p.Value * tables.Element(p.Key).MuEnOverRho(keV));

    /// <summary>Mass attenuation coefficient (cm²/g) of <paramref name="material"/> at <paramref name="keV"/> from the shipped tables.</summary>
    public static double MassAttenuation(PhantomMaterial material, double keV) =>
        MassAttenuation(material.MassFractions, keV, CrossSectionTables.Load());

    /// <summary>Linear attenuation coefficient μ (1/cm) = (μ/ρ in cm²/g) · (ρ in g/cm³).</summary>
    public static double LinearAttenuationPerCm(double massAttenuationCm2PerG, double densityGPerCm3) =>
        massAttenuationCm2PerG * densityGPerCm3;

    /// <summary>Linear attenuation coefficient μ (1/cm) of <paramref name="material"/> at <paramref name="keV"/> from the shipped tables.</summary>
    public static double LinearAttenuationPerCm(PhantomMaterial material, double keV) =>
        LinearAttenuationPerCm(MassAttenuation(material, keV), material.DensityGPerCm3.Value);

    /// <summary>Electrons per gram: N_A Σ wᵢ Zᵢ / Aᵢ (atomic weights from the tables, g/mol).</summary>
    public static double ElectronsPerGram(IReadOnlyDictionary<int, double> massFractions, CrossSectionTables tables) =>
        AvogadroPerMol * massFractions.Sum(p => p.Value * p.Key / tables.Element(p.Key).AtomicWeight);

    /// <summary>Electron density, electrons/cm³: ρ · N_A Σ wᵢ Zᵢ / Aᵢ.</summary>
    public static double ElectronDensityPerCm3(PhantomMaterial material, CrossSectionTables tables) =>
        material.DensityGPerCm3.Value * ElectronsPerGram(material.MassFractions, tables);

    /// <summary>Electron density relative to liquid water (<see cref="BuiltInMaterials.Water"/>).</summary>
    public static double RelativeElectronDensity(PhantomMaterial material, CrossSectionTables tables) =>
        ElectronDensityPerCm3(material, tables) / ElectronDensityPerCm3(BuiltInMaterials.Water, tables);

    /// <summary>MR partial volume: a voxel holding compartments with volume fractions fᵢ (Σf = 1) has signal Σ fᵢ Sᵢ.</summary>
    public static double PartialVolumeSignal(IReadOnlyList<(double VolumeFraction, double Signal)> compartments)
    {
        CheckFractions(compartments.Select(c => c.VolumeFraction), nameof(compartments));
        return compartments.Sum(c => c.VolumeFraction * c.Signal);
    }

    /// <summary>
    /// Relaxation time (ms) of a homogeneous mixture (fast exchange): rates average, 1/T = Σ fᵢ / Tᵢ. Applies to T1 and T2 alike;
    /// it is not the average of the times.
    /// </summary>
    public static double MixtureRelaxationTimeMs(IReadOnlyList<(double VolumeFraction, double RelaxationTimeMs)> components)
    {
        CheckFractions(components.Select(c => c.VolumeFraction), nameof(components));
        if (components.Any(c => !(c.RelaxationTimeMs > 0.0)))
            throw new ArgumentOutOfRangeException(nameof(components), "Relaxation times must be positive (ms).");
        return 1.0 / components.Sum(c => c.VolumeFraction / c.RelaxationTimeMs);
    }

    /// <summary>Effective speed of sound (m/s) along a path crossing segments with path-length fractions fᵢ: travel times add, 1/c = Σ fᵢ / cᵢ.</summary>
    public static double PathSpeedOfSound(IReadOnlyList<(double PathFraction, double SpeedMPerS)> segments)
    {
        CheckFractions(segments.Select(s => s.PathFraction), nameof(segments));
        if (segments.Any(s => !(s.SpeedMPerS > 0.0)))
            throw new ArgumentOutOfRangeException(nameof(segments), "Speeds of sound must be positive (m/s).");
        return 1.0 / segments.Sum(s => s.PathFraction / s.SpeedMPerS);
    }

    private static void CheckFractions(IEnumerable<double> fractions, string name)
    {
        double sum = 0.0;
        int count = 0;
        foreach (double f in fractions)
        {
            if (!(f >= 0.0 && f <= 1.0)) throw new ArgumentOutOfRangeException(name, f, "Each fraction must be within [0, 1].");
            sum += f;
            count++;
        }
        if (count == 0) throw new ArgumentException("At least one component is needed.", name);
        if (Math.Abs(sum - 1.0) > FractionSumTolerance)
            throw new ArgumentException($"Fractions sum to {sum:R}, not 1 (tolerance {FractionSumTolerance}).", name);
    }
}
