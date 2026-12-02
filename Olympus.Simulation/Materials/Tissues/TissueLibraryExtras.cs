namespace Olympus.Simulation.Materials.Tissues;

/// <summary>
/// Blood-oxygenation (BOLD) constants for simulated fMRI, each a cited value by name: <c>deltaChiDeoxyOxyPpmPerHct</c>,
/// <c>haematocrit</c>, <c>venousOxygenSaturation</c>, <c>cbvFractionGrey</c>, <c>cbvFractionWhite</c>,
/// <c>signalChangePercent1.5</c>, <c>signalChangePercent3.0</c>.
/// </summary>
public sealed record BoldConstants(IReadOnlyDictionary<string, TissueValue> Values)
{
    /// <summary>The named value, or null when the library has none.</summary>
    public TissueValue? this[string name] => Values.TryGetValue(name, out TissueValue? v) ? v : null;
}

/// <summary>One resonance of the fat spectrum: offset from water (ppm) and its share of the fat signal.</summary>
public sealed record FatPeak(double OffsetPpm, double RelativeAmplitude);

/// <summary>
/// The multi-peak fat spectrum for chemical-shift and Dixon simulation, with the fat T1/T2 by field strength. The peak amplitudes
/// sum to 1.
/// </summary>
public sealed record FatSpectrum(
    IReadOnlyList<FatPeak> Peaks,
    string Source,
    string Where,
    IReadOnlyDictionary<string, TissueMrAtField> ByFieldTesla);

/// <summary>The kind of a contrast agent.</summary>
public enum ContrastAgentKind
{
    /// <summary>Iodinated, for CT, angiography and fluoroscopy.</summary>
    Iodinated,

    /// <summary>Gadolinium chelate, for MR.</summary>
    Gadolinium,
}

/// <summary>
/// An iodinated or gadolinium contrast agent: cited values by name (concentration, dose, injection rate, plasma half-lives,
/// relaxivities <c>r1@1.5</c>, <c>r2@3.0</c> …, CT enhancement per mg I/ml) and how it distributes.
/// </summary>
public sealed record ContrastAgent(
    string Key,
    string DisplayName,
    ContrastAgentKind Kind,
    string Distribution,
    IReadOnlyDictionary<string, TissueValue> Values)
{
    /// <summary>The named value, or null when the library has none.</summary>
    public TissueValue? this[string name] => Values.TryGetValue(name, out TissueValue? v) ? v : null;
}
