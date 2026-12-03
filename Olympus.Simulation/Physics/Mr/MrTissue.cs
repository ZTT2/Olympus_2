using Olympus.Simulation.Materials.Tissues;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// The MR parameters of one tissue at one field strength, with every value filled in: proton density (relative to water), T1, T2 and
/// T2* in ms, the apparent diffusion coefficient in mm²/s, the volume susceptibility in ppm (SI) and the triglyceride fat fraction.
/// Made from the tissue library by <see cref="FromLibrary"/>; a missing value is an error rather than a silent default, so a gap
/// has to be filled by the library or by a <see cref="TissueOverride"/>.
/// </summary>
public sealed record MrTissue(
    string Key,
    double FieldTesla,
    double ProtonDensity,
    double T1Ms,
    double T2Ms,
    double T2StarMs,
    double AdcMm2PerS,
    double SusceptibilityPpm,
    double FatFraction)
{
    /// <summary>
    /// The parameters of <paramref name="tissue"/> at <paramref name="fieldTesla"/> (1.5 or 3 T), with <paramref name="fill"/>'s values
    /// taking precedence over the library's.
    /// </summary>
    /// <exception cref="InvalidOperationException">A value is in neither the library nor <paramref name="fill"/>; the message lists them.</exception>
    public static MrTissue FromLibrary(TissueClass tissue, double fieldTesla, TissueOverride? fill = null)
    {
        ArgumentNullException.ThrowIfNull(tissue);
        if (fill is not null && fill.TissueKey != tissue.Key) throw new ArgumentException($"The override is for '{fill.TissueKey}', not '{tissue.Key}'.", nameof(fill));
        TissueMrAtField? atField = tissue.Mr?.At(fieldTesla);
        var missing = new List<string>();
        double Pick(double? overridden, TissueValue? library, string name)
        {
            if (overridden is double o) return o;
            if (library is not null) return library.Value;
            missing.Add(name);
            return double.NaN;
        }

        double pd = Pick(fill?.ProtonDensity, atField?.ProtonDensity, "proton density");
        // A tissue with no MR-visible protons (air, cortical bone at clinical echo times) gives no signal, so its relaxation
        // times and ADC do not matter: missing ones are taken as 0 instead of being an error.
        double PickSignal(double? overridden, TissueValue? library, string name) =>
            pd == 0 && overridden is null && library is null ? 0 : Pick(overridden, library, name);
        double t1 = PickSignal(fill?.T1Ms, atField?.T1Ms, "T1");
        double t2 = PickSignal(fill?.T2Ms, atField?.T2Ms, "T2");
        double t2Star = PickSignal(fill?.T2StarMs, atField?.T2StarMs, "T2*");
        double adc = PickSignal(fill?.AdcMm2PerS, tissue.Mr?.AdcMm2PerS, "ADC");
        double chi = Pick(fill?.SusceptibilityPpm, tissue.Mr?.MagneticSusceptibilityPpm, "susceptibility");
        double ff = Pick(fill?.FatFraction, tissue.Mr?.FatFraction, "fat fraction");
        if (missing.Count > 0)
            throw new InvalidOperationException($"Tissue '{tissue.Key}' has no {string.Join(", ", missing)} at {TissueLibrary.FieldKey(fieldTesla)} T in the library or the override.");
        return new MrTissue(tissue.Key, fieldTesla, pd, t1, t2, t2Star, adc, chi, ff).Validated();
    }

    /// <summary>This tissue with <paramref name="change"/>'s values in place of its own (a pathology, or a test value).</summary>
    public MrTissue With(TissueOverride change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (change.TissueKey != Key) throw new ArgumentException($"The override is for '{change.TissueKey}', not '{Key}'.", nameof(change));
        return new MrTissue(
            Key,
            FieldTesla,
            change.ProtonDensity ?? ProtonDensity,
            change.T1Ms ?? T1Ms,
            change.T2Ms ?? T2Ms,
            change.T2StarMs ?? T2StarMs,
            change.AdcMm2PerS ?? AdcMm2PerS,
            change.SusceptibilityPpm ?? SusceptibilityPpm,
            change.FatFraction ?? FatFraction).Validated();
    }

    private MrTissue Validated()
    {
        // Air has no MR-visible protons and no relaxation times; a zero proton density allows zero times.
        bool noSignal = ProtonDensity == 0;
        if (!(ProtonDensity >= 0) || !double.IsFinite(ProtonDensity)) throw new InvalidOperationException($"Tissue '{Key}': proton density {ProtonDensity} is not a non-negative number.");
        if (!noSignal && !(T1Ms > 0 && T2Ms > 0 && T2StarMs > 0)) throw new InvalidOperationException($"Tissue '{Key}': relaxation times must be positive.");
        if (!noSignal && T2StarMs > T2Ms) throw new InvalidOperationException($"Tissue '{Key}': T2* ({T2StarMs} ms) cannot exceed T2 ({T2Ms} ms).");
        if (!(AdcMm2PerS >= 0)) throw new InvalidOperationException($"Tissue '{Key}': the ADC must be non-negative.");
        if (!(FatFraction is >= 0 and <= 1)) throw new InvalidOperationException($"Tissue '{Key}': the fat fraction must be between 0 and 1.");
        if (!double.IsFinite(SusceptibilityPpm)) throw new InvalidOperationException($"Tissue '{Key}': the susceptibility must be a number.");
        return this;
    }
}

/// <summary>
/// Values that replace a tissue's library values (decision D23): a pathology such as an infarct (lower ADC, longer T2), or a gap the
/// library does not fill yet. Only the values that are set change. <see cref="Reason"/> says why, and goes into the study's notes.
/// </summary>
public sealed record TissueOverride(string TissueKey, string Reason)
{
    /// <summary>Proton density relative to water, or null to keep the tissue's.</summary>
    public double? ProtonDensity { get; init; }

    /// <summary>T1 in ms, or null to keep the tissue's.</summary>
    public double? T1Ms { get; init; }

    /// <summary>T2 in ms, or null to keep the tissue's.</summary>
    public double? T2Ms { get; init; }

    /// <summary>T2* in ms, or null to keep the tissue's.</summary>
    public double? T2StarMs { get; init; }

    /// <summary>Apparent diffusion coefficient in mm²/s, or null to keep the tissue's.</summary>
    public double? AdcMm2PerS { get; init; }

    /// <summary>Volume susceptibility in ppm (SI), or null to keep the tissue's.</summary>
    public double? SusceptibilityPpm { get; init; }

    /// <summary>Triglyceride fat fraction (0–1), or null to keep the tissue's.</summary>
    public double? FatFraction { get; init; }
}
