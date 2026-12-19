using System.Globalization;

namespace Olympus.PhantomQa.Nm;

/// <summary>
/// The nuclear-medicine header values an analysis reads (<see cref="QaSeries.Attributes"/> keys), and the SUV arithmetic. A PET series
/// carries them from the Radiopharmaceutical Information Sequence and the series times; a gamma-camera image carries none of them.
/// </summary>
public static class NmAttributes
{
    /// <summary>Pixel units (DICOM Units, 0054,1001): "BQML" for a PET image in Bq/mL.</summary>
    public const string Units = "PetUnits";

    /// <summary>Radionuclide Total Dose, Bq.</summary>
    public const string InjectedDoseBq = "PetInjectedDoseBq";

    /// <summary>Radiopharmaceutical Start Time, seconds after midnight.</summary>
    public const string InjectionSeconds = "PetInjectionSeconds";

    /// <summary>Radionuclide Half Life, seconds.</summary>
    public const string HalfLifeSeconds = "PetHalfLifeSeconds";

    /// <summary>Patient Weight, kg.</summary>
    public const string WeightKg = "PetWeightKg";

    /// <summary>The acquisition (else series) time of the first image, seconds after midnight.</summary>
    public const string ScanSeconds = "PetScanSeconds";

    /// <summary>Decay Correction (0054,1102): "START", "ADMIN" or "NONE".</summary>
    public const string DecayCorrection = "PetDecayCorrection";

    /// <summary>Counts per pixel of a gamma-camera image are the values as stored; the pixel unit of a PET image is <see cref="Units"/>.</summary>
    public const string Bqml = "BQML";

    /// <summary>The fraction left after <paramref name="seconds"/> of decay with half-life <paramref name="halfLifeSeconds"/>.</summary>
    public static double DecayFactor(double seconds, double halfLifeSeconds) => Math.Pow(2, -seconds / halfLifeSeconds);

    /// <summary>
    /// The factor that turns a PET concentration in Bq/mL into SUV (body weight; QIBA FDG-PET profile, DICOM PS3.3 C.8.9.1): the weight in
    /// grams over the injected activity decayed to the scan time. A scan taken the day after the injection counts a day more (a negative
    /// interval is taken as crossing midnight). Null, with the reason, when the header lacks a value or the pixels are not decay corrected to the start.
    /// </summary>
    public static (double? Factor, string? Why) SuvFactor(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        string units = series.Attributes.GetValueOrDefault(Units) ?? string.Empty;
        if (!string.Equals(units, Bqml, StringComparison.OrdinalIgnoreCase))
            return (null, units.Length == 0 ? "The image has no Units (BQML) in its header." : $"The image units are {units}, not Bq/mL: SUV needs BQML.");
        string decay = series.Attributes.GetValueOrDefault(DecayCorrection) ?? string.Empty;
        if (decay.Equals("NONE", StringComparison.OrdinalIgnoreCase)) return (null, "The image is not decay corrected: SUV is not defined.");
        if (series.Number(InjectedDoseBq) is not { } dose || !(dose > 0)) return (null, "The header has no injected dose.");
        if (series.Number(WeightKg) is not { } weight || !(weight > 0)) return (null, "The header has no patient weight.");
        if (series.Number(HalfLifeSeconds) is not { } half || !(half > 0)) return (null, "The header has no half-life.");
        if (series.Number(InjectionSeconds) is not { } inj || series.Number(ScanSeconds) is not { } scan) return (null, "The header has no injection or scan time.");
        double dt = scan - inj;
        if (dt < 0) dt += 86400;
        return (weight * 1000 / (dose * DecayFactor(dt, half)), null);
    }

    /// <summary>
    /// The factor from a typed phantom: <paramref name="volumeMl"/> of water holding <paramref name="activityBq"/> at <paramref name="assaySeconds"/>
    /// (seconds after midnight), scanned at <paramref name="scanSeconds"/>. The phantom's volume stands in for the patient's weight (1 g/mL).
    /// </summary>
    public static double? TypedFactor(double activityBq, double volumeMl, double assaySeconds, double scanSeconds, double halfLifeSeconds)
    {
        if (!(activityBq > 0) || !(volumeMl > 0) || !(halfLifeSeconds > 0)) return null;
        double dt = scanSeconds - assaySeconds;
        if (dt < 0) dt += 86400;
        return volumeMl / (activityBq * DecayFactor(dt, halfLifeSeconds));
    }

    /// <summary>Text for a result line.</summary>
    internal static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
