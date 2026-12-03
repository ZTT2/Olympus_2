using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Materials.Tissues;

/// <summary>Elemental composition of a tissue class: percent by mass per element symbol, with its source.</summary>
public sealed record TissueComposition(
    IReadOnlyDictionary<string, double> MassFractionsPercent,
    string Source,
    string Where,
    TissueValueBasis Basis,
    string? ProxyOf = null,
    string? Note = null);

/// <summary>MR properties of a tissue class at one field strength (any may be missing).</summary>
public sealed record TissueMrAtField(TissueValue? ProtonDensity, TissueValue? T1Ms, TissueValue? T2Ms, TissueValue? T2StarMs);

/// <summary>Field-independent MR properties of a tissue class.</summary>
public sealed record TissueMr(
    IReadOnlyDictionary<string, TissueMrAtField> ByFieldTesla,
    TissueValue? AdcMm2PerS,
    TissueValue? FatFraction,
    TissueValue? MagneticSusceptibilityPpm)
{
    /// <summary>The properties at <paramref name="fieldTesla"/> (1.5 or 3.0), or null when the library has none at that field.</summary>
    public TissueMrAtField? At(double fieldTesla) =>
        ByFieldTesla.TryGetValue(TissueLibrary.FieldKey(fieldTesla), out TissueMrAtField? f) ? f : null;
}

/// <summary>Acoustic properties of a tissue class (ultrasound).</summary>
public sealed record TissueAcoustic(
    TissueValue? SpeedOfSoundMPerS,
    TissueValue? DensityGPerCm3,
    TissueValue? AttenuationDbPerCmPerMHz,
    TissueValue? FrequencyExponent,
    TissueValue? NonlinearityBOverA,
    TissueValue? BackscatterRelativeDb,
    string? Echogenicity)
{
    /// <summary>Characteristic acoustic impedance, density × speed (MRayl), or null when either is missing.</summary>
    public double? ImpedanceMRayl =>
        SpeedOfSoundMPerS is { } c && DensityGPerCm3 is { } rho ? rho.Value * 1000.0 * c.Value / 1e6 : null;

    /// <summary>Attenuation (dB/cm) at <paramref name="frequencyMHz"/>: α0·f^n, or null when α0 is missing (n defaults to 1).</summary>
    public double? AttenuationDbPerCm(double frequencyMHz) =>
        AttenuationDbPerCmPerMHz is { } a ? a.Value * Math.Pow(frequencyMHz, FrequencyExponent?.Value ?? 1.0) : null;
}

/// <summary>
/// Blood volume, flow and the contrast-agent distribution space of a tissue class. <see cref="BloodVolumeFraction"/> is the
/// microvascular blood (capillaries and small vessels, ml blood per ml tissue) that CT perfusion, DCE-MRI or PET measure: the large
/// vessels are structures of their own in an anatomical phantom, so they must not be counted again here.
/// <see cref="RegionalBloodVolumeMl"/> is the ICRP 89 regional blood of the organ's body region, large vessels included (blood loss,
/// dosimetry); never use it for image contrast.
/// </summary>
public sealed record TissuePerfusion(
    TissueValue? BloodVolumeFraction,
    TissueValue? PerfusionMlPer100gPerMin,
    TissueValue? ExtravascularExtracellularVolumeFraction,
    TissueValue? KTransPerMin,
    TissueValue? RegionalBloodVolumeMl = null);

/// <summary>
/// One tissue class of the tissue library (liver, cortical bone, CSF …): composition and density for x-ray work, MR, acoustic and
/// perfusion properties, every value cited. Each structure of an anatomical phantom is assigned one tissue class.
/// </summary>
public sealed record TissueClass(
    string Key,
    string DisplayName,
    string Group,
    TissueComposition Composition,
    TissueValue DensityGPerCm3,
    TissueMr? Mr,
    TissueAcoustic? Acoustic,
    TissuePerfusion? Perfusion)
{
    /// <summary>Key prefix of the phantom materials made from tissue classes (<c>tissue-liver</c>).</summary>
    public const string MaterialKeyPrefix = "tissue-";

    /// <summary>Mass fractions by atomic number (Z → w, Σw = 1), from the percentages normalised to their sum.</summary>
    public IReadOnlyDictionary<int, double> MassFractions()
    {
        double sum = Composition.MassFractionsPercent.Values.Sum();
        return Composition.MassFractionsPercent.ToDictionary(p => Elements.AtomicNumber(p.Key), p => p.Value / sum);
    }

    /// <summary>Electrons per cm³ (×10²³), from the composition, the density and the XCOM 3.1 atomic weights.</summary>
    public double ElectronDensityE23PerCm3(CrossSectionTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        double perGram = MassFractions().Sum(p => p.Value * p.Key / tables.Element(p.Key).AtomicWeight);
        return perGram * 6.02214076 * DensityGPerCm3.Value; // N_A = 6.02214076e23 (CODATA 2018), result in units of 1e23
    }

    /// <summary>Electron density relative to liquid water (the CT and radiotherapy convention).</summary>
    public double RelativeElectronDensity(CrossSectionTables tables)
    {
        double water = BuiltInMaterials.Water.MassFractions.Sum(p => p.Value * p.Key / tables.Element(p.Key).AtomicWeight)
                       * 6.02214076 * BuiltInMaterials.Water.DensityGPerCm3.Value;
        return ElectronDensityE23PerCm3(tables) / water;
    }

    /// <summary>
    /// This tissue as a phantom material (key <c>tissue-&lt;key&gt;</c>), so the existing x-ray, MR and acoustic code can image it.
    /// Values keep the library as their source; the per-value citations stay in the library.
    /// </summary>
    public PhantomMaterial ToPhantomMaterial(int libraryVersion)
    {
        var relax = Mr?.ByFieldTesla
            .Select(p => new MrRelaxation(
                double.Parse(p.Key, System.Globalization.CultureInfo.InvariantCulture),
                p.Value.T1Ms is { } t1 ? new Sourced<double>(t1.Value, SourceId.TissueLibrary) : null,
                p.Value.T2Ms is { } t2 ? new Sourced<double>(t2.Value, SourceId.TissueLibrary) : null))
            .OrderBy(r => r.FieldStrengthTesla)
            .ToList();
        AcousticProperties? acoustic = Acoustic is null ? null : new AcousticProperties(
            Acoustic.SpeedOfSoundMPerS is { } c ? new Sourced<double>(c.Value, SourceId.TissueLibrary) : null,
            Acoustic.AttenuationDbPerCmPerMHz is { } a ? new Sourced<double>(a.Value, SourceId.TissueLibrary) : null,
            Acoustic.DensityGPerCm3 is { } d ? new Sourced<double>(d.Value, SourceId.TissueLibrary) : null);
        return new PhantomMaterial(MaterialKeyPrefix + Key, DisplayName, $"tissue library v{libraryVersion}", MassFractions(),
            SourceId.TissueLibrary, new Sourced<double>(DensityGPerCm3.Value, SourceId.TissueLibrary), relax, acoustic);
    }
}

/// <summary>Element symbols of the tissue library.</summary>
public static class Elements
{
    private static readonly string[] Symbols =
    [
        "", "H", "He", "Li", "Be", "B", "C", "N", "O", "F", "Ne", "Na", "Mg", "Al", "Si", "P", "S", "Cl", "Ar", "K", "Ca",
        "Sc", "Ti", "V", "Cr", "Mn", "Fe", "Co", "Ni", "Cu", "Zn", "Ga", "Ge", "As", "Se", "Br", "Kr", "Rb", "Sr", "Y", "Zr",
        "Nb", "Mo", "Tc", "Ru", "Rh", "Pd", "Ag", "Cd", "In", "Sn", "Sb", "Te", "I",
    ];

    /// <summary>The atomic number of <paramref name="symbol"/> (H to I); throws <see cref="KeyNotFoundException"/> naming it otherwise.</summary>
    public static int AtomicNumber(string symbol)
    {
        int z = Array.IndexOf(Symbols, symbol);
        return z > 0 ? z : throw new KeyNotFoundException($"Unknown element symbol '{symbol}' (the tissue library knows H to I).");
    }
}
