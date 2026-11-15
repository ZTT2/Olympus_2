using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Materials;

/// <summary>Imaging modality whose material properties a simulation needs.</summary>
public enum Modality
{
    /// <summary>X-ray imaging (radiography, fluoroscopy, mammography, CT): elemental composition and density.</summary>
    XRay,
    /// <summary>Magnetic resonance: T1 and T2 relaxation times.</summary>
    MagneticResonance,
    /// <summary>Ultrasound: speed of sound, attenuation and density.</summary>
    Ultrasound,
}

/// <summary>A property of a phantom material that a modality may need.</summary>
public enum MaterialProperty
{
    /// <summary>Elemental mass fractions.</summary>
    ElementalComposition,
    /// <summary>Mass density, g/cm³.</summary>
    Density,
    /// <summary>Longitudinal relaxation time T1, ms (per field strength).</summary>
    T1,
    /// <summary>Transverse relaxation time T2, ms (per field strength).</summary>
    T2,
    /// <summary>Speed of sound, m/s.</summary>
    SpeedOfSound,
    /// <summary>Acoustic attenuation coefficient, dB/(cm·MHz).</summary>
    AcousticAttenuation,
    /// <summary>Density used for acoustic impedance, g/cm³.</summary>
    AcousticDensity,
}

/// <summary>
/// Marks a phantom material whose density (and possibly composition) is a starting value to be fitted to a measured target, e.g.
/// "+955 HU at 120 kV". <see cref="IsFitted"/> stays false until the fit has been done.
/// </summary>
public sealed record MaterialFit(string Target, bool IsFitted);

/// <summary>A value together with the source it was taken from.</summary>
public readonly record struct Sourced<T>(T Value, SourceId Source);

/// <summary>MR relaxation times of a material at one field strength; each time carries its own source and may be missing.</summary>
public sealed record MrRelaxation(double FieldStrengthTesla, Sourced<double>? T1Ms, Sourced<double>? T2Ms);

/// <summary>Acoustic properties of a material; each value carries its own source and may be missing.</summary>
public sealed record AcousticProperties(Sourced<double>? SpeedOfSoundMPerS, Sourced<double>? AttenuationDbPerCmPerMHz, Sourced<double>? DensityGPerCm3);

/// <summary>
/// A phantom material: elemental mass fractions (Z → w, Σw = 1) and density for X-ray work, plus optional MR and acoustic properties.
/// Every value carries a source id; a property that has no sourced value is reported by <see cref="MissingProperties"/>, never guessed.
/// </summary>
public sealed class PhantomMaterial
{
    /// <summary>Allowed deviation of Σw from 1.</summary>
    public const double FractionSumTolerance = 1e-6;

    private const int MaxZ = 100;

    /// <summary>Creates a material; throws if the composition does not sum to 1 or a value is out of range.</summary>
    public PhantomMaterial(
        string key,
        string displayName,
        string variantName,
        IReadOnlyDictionary<int, double> massFractions,
        SourceId compositionSource,
        Sourced<double> densityGPerCm3,
        IReadOnlyList<MrRelaxation>? mrRelaxation = null,
        AcousticProperties? acoustic = null,
        MaterialFit? fit = null)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Any(c => char.IsWhiteSpace(c) || char.IsUpper(c)))
            throw new ArgumentException("A material key is lower-case with no spaces, e.g. 'icru44-muscle'.", nameof(key));
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(massFractions);
        if (massFractions.Count == 0)
            throw new ArgumentException("A material needs at least one element.", nameof(massFractions));
        foreach (var (z, w) in massFractions)
        {
            if (z < 1 || z > MaxZ) throw new ArgumentOutOfRangeException(nameof(massFractions), z, "Atomic number must be 1-100.");
            if (!(w > 0.0 && w <= 1.0)) throw new ArgumentOutOfRangeException(nameof(massFractions), w, $"Mass fraction of Z={z} must be in (0, 1].");
        }
        double sum = massFractions.Values.Sum();
        if (Math.Abs(sum - 1.0) > FractionSumTolerance)
            throw new ArgumentException($"Mass fractions of '{key}' sum to {sum:R}, not 1 (tolerance {FractionSumTolerance}).", nameof(massFractions));
        if (!(densityGPerCm3.Value > 0.0 && double.IsFinite(densityGPerCm3.Value)))
            throw new ArgumentOutOfRangeException(nameof(densityGPerCm3), densityGPerCm3.Value, "Density must be positive (g/cm³).");
        Key = key;
        DisplayName = displayName;
        VariantName = variantName;
        MassFractions = new SortedDictionary<int, double>(massFractions.ToDictionary(p => p.Key, p => p.Value));
        CompositionSource = compositionSource;
        DensityGPerCm3 = densityGPerCm3;
        MrRelaxation = mrRelaxation ?? [];
        Acoustic = acoustic;
        Fit = fit;
    }

    /// <summary>Stable identifier, e.g. <c>water</c> or <c>icru44-muscle</c>.</summary>
    public string Key { get; }

    /// <summary>Name shown to the user.</summary>
    public string DisplayName { get; }

    /// <summary>Which variant of the material this is (e.g. the compilation or density convention); may be empty.</summary>
    public string VariantName { get; }

    /// <summary>Elemental mass fractions, Z → w, ascending Z; Σw = 1 within <see cref="FractionSumTolerance"/>.</summary>
    public IReadOnlyDictionary<int, double> MassFractions { get; }

    /// <summary>Source of <see cref="MassFractions"/>.</summary>
    public SourceId CompositionSource { get; }

    /// <summary>Mass density in g/cm³ with its source.</summary>
    public Sourced<double> DensityGPerCm3 { get; }

    /// <summary>MR relaxation times by field strength (empty when none are sourced).</summary>
    public IReadOnlyList<MrRelaxation> MrRelaxation { get; }

    /// <summary>Acoustic properties, or null when none are sourced.</summary>
    public AcousticProperties? Acoustic { get; }

    /// <summary>Fit status for a material whose values are to be fitted to a measured target; null for a cited material.</summary>
    public MaterialFit? Fit { get; }

    /// <summary>True when the material still waits for its fit (<see cref="Fit"/> set and not yet fitted).</summary>
    public bool NeedsFit => Fit is { IsFitted: false };

    /// <summary>The properties <paramref name="modality"/> needs that this material has no sourced value for (empty when complete).</summary>
    public IReadOnlyList<MaterialProperty> MissingProperties(Modality modality)
    {
        var missing = new List<MaterialProperty>();
        switch (modality)
        {
            case Modality.XRay:
                break; // composition and density are required by the constructor
            case Modality.MagneticResonance:
                if (MrRelaxation.Count == 0 || MrRelaxation.Any(r => r.T1Ms is null)) missing.Add(MaterialProperty.T1);
                if (MrRelaxation.Count == 0 || MrRelaxation.Any(r => r.T2Ms is null)) missing.Add(MaterialProperty.T2);
                break;
            case Modality.Ultrasound:
                if (Acoustic?.SpeedOfSoundMPerS is null) missing.Add(MaterialProperty.SpeedOfSound);
                if (Acoustic?.AttenuationDbPerCmPerMHz is null) missing.Add(MaterialProperty.AcousticAttenuation);
                if (Acoustic?.DensityGPerCm3 is null) missing.Add(MaterialProperty.AcousticDensity);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(modality), modality, "Unknown modality.");
        }
        return missing;
    }

    /// <inheritdoc />
    public override string ToString() => string.IsNullOrEmpty(VariantName) ? DisplayName : $"{DisplayName} ({VariantName})";
}
