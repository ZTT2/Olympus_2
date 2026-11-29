using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// The dose estimates the physicist can calculate from measured or supplied values. Every formula is written out
/// here so it can be checked line by line. Anything that needs a value the physicist must supply (an output
/// measurement, a backscatter factor, a fetal dose method) is an input, never a default.
/// </summary>
public static class DoseCalculator
{
    /// <summary>
    /// Effective-dose conversion factors for CT, in mSv per (mGy·cm) of dose-length product, for adult
    /// reference values. These are approximate published values (ICRP 102) and must be checked against the reference
    /// the facility has adopted before clinical use.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> CtConversionFactors = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
    {
        ["Head"] = 0.0021,
        ["Neck"] = 0.0059,
        ["Chest"] = 0.014,
        ["Abdomen"] = 0.015,
        ["Pelvis"] = 0.015,
    };

    /// <summary>
    /// Entrance surface dose for a radiograph: ESD = Output × mAs × (reference distance ÷ focus-to-skin distance)² × backscatter factor.
    /// </summary>
    /// <param name="outputMgyPerMas">Measured air output at the reference distance, in mGy per mAs.</param>
    /// <param name="mAs">Exposure in mAs.</param>
    /// <param name="referenceDistanceCm">The distance the output was measured at, in cm.</param>
    /// <param name="focusToSkinCm">Focus-to-skin distance for this exposure, in cm.</param>
    /// <param name="backscatterFactor">Backscatter factor for the beam quality, at least 1.</param>
    public static double RadiographEntranceSurfaceDoseMgy(double outputMgyPerMas, double mAs, double referenceDistanceCm,
        double focusToSkinCm, double backscatterFactor)
    {
        RequirePositive(outputMgyPerMas, nameof(outputMgyPerMas));
        RequirePositive(mAs, nameof(mAs));
        RequirePositive(referenceDistanceCm, nameof(referenceDistanceCm));
        RequirePositive(focusToSkinCm, nameof(focusToSkinCm));
        RequireAtLeastOne(backscatterFactor, nameof(backscatterFactor));
        var inverseSquare = Math.Pow(referenceDistanceCm / focusToSkinCm, 2);
        return outputMgyPerMas * mAs * inverseSquare * backscatterFactor;
    }

    /// <summary>
    /// Entrance surface dose for fluoroscopy: ESD = air kerma rate × screening time × (reference distance ÷ focus-to-skin distance)² × backscatter factor.
    /// </summary>
    /// <param name="airKermaRateMgyPerMin">Air kerma rate at the reference distance, in mGy per minute.</param>
    /// <param name="minutes">Screening time in minutes.</param>
    public static double FluoroscopyEntranceSurfaceDoseMgy(double airKermaRateMgyPerMin, double minutes, double referenceDistanceCm,
        double focusToSkinCm, double backscatterFactor)
    {
        RequirePositive(airKermaRateMgyPerMin, nameof(airKermaRateMgyPerMin));
        RequirePositive(minutes, nameof(minutes));
        RequirePositive(referenceDistanceCm, nameof(referenceDistanceCm));
        RequirePositive(focusToSkinCm, nameof(focusToSkinCm));
        RequireAtLeastOne(backscatterFactor, nameof(backscatterFactor));
        var inverseSquare = Math.Pow(referenceDistanceCm / focusToSkinCm, 2);
        return airKermaRateMgyPerMin * minutes * inverseSquare * backscatterFactor;
    }

    /// <summary>Dose-length product for a CT examination: DLP = CTDIvol × scan length, in mGy·cm.</summary>
    public static double DoseLengthProductMgyCm(double ctdiVolMgy, double scanLengthCm)
    {
        RequirePositive(ctdiVolMgy, nameof(ctdiVolMgy));
        RequirePositive(scanLengthCm, nameof(scanLengthCm));
        return ctdiVolMgy * scanLengthCm;
    }

    /// <summary>Effective dose for a CT region: E = k × DLP, in mSv. Null when the region has no factor.</summary>
    public static double? CtEffectiveDoseMsv(double doseLengthProductMgyCm, string region)
    {
        if (!CtConversionFactors.TryGetValue(region, out var k)) return null;
        RequirePositive(doseLengthProductMgyCm, nameof(doseLengthProductMgyCm));
        return k * doseLengthProductMgyCm;
    }

    /// <summary>
    /// Skin dose from the displayed reference air kerma of a fluoroscopy unit:
    /// D_skin = Ka,r × (focus-to-reference-point ÷ focus-to-skin)² × backscatter factor × table transmission.
    /// The interventional reference point is 15 cm towards the focus from isocentre (IEC 60601-2-43), so the focus-to-IRP
    /// distance is the source-to-isocentre distance minus 15 cm.
    /// </summary>
    /// <param name="tableTransmission">Fraction of the beam passing the table and pad (at most 1; use 1 when the beam doesn't pass the table).</param>
    public static double SkinDoseFromReferenceAirKermaMgy(double referenceAirKermaMgy, double focusToReferencePointCm, double focusToSkinCm,
        double backscatterFactor, double tableTransmission)
    {
        RequirePositive(referenceAirKermaMgy, nameof(referenceAirKermaMgy));
        RequirePositive(focusToReferencePointCm, nameof(focusToReferencePointCm));
        RequirePositive(focusToSkinCm, nameof(focusToSkinCm));
        RequireAtLeastOne(backscatterFactor, nameof(backscatterFactor));
        RequireFraction(tableTransmission, nameof(tableTransmission));
        return referenceAirKermaMgy * Math.Pow(focusToReferencePointCm / focusToSkinCm, 2) * backscatterFactor * tableTransmission;
    }

    /// <summary>Effective diameter from the AP and lateral dimensions: D_eff = √(AP × LAT), in cm.</summary>
    public static double EffectiveDiameterCm(double apCm, double lateralCm)
    {
        RequirePositive(apCm, nameof(apCm));
        RequirePositive(lateralCm, nameof(lateralCm));
        return Math.Sqrt(apCm * lateralCm);
    }

    /// <summary>
    /// Size-specific dose estimate (AAPM Report 204): SSDE = f × CTDIvol with f = a·e^(−b·D_eff). The fit coefficients
    /// depend on the CTDI phantom the scanner reports against: 32 cm (body) a = 3.704369, b = 0.03671937;
    /// 16 cm (head) a = 1.874799, b = 0.03871313. The fit is calculated at any diameter; outside the diameters it was
    /// derived over (<see cref="SsdeFitRangeCm"/>) the worksheet flags the result.
    /// </summary>
    public static double SizeSpecificDoseEstimateMgy(double ctdiVolMgy, double effectiveDiameterCm, int phantomCm)
    {
        RequirePositive(ctdiVolMgy, nameof(ctdiVolMgy));
        RequirePositive(effectiveDiameterCm, nameof(effectiveDiameterCm));
        var (a, b) = phantomCm switch
        {
            32 => (3.704369, 0.03671937),
            16 => (1.874799, 0.03871313),
            _ => throw new ArgumentOutOfRangeException(nameof(phantomCm), phantomCm, "The CTDI phantom is 16 or 32 cm.")
        };
        return a * Math.Exp(-b * effectiveDiameterCm) * ctdiVolMgy;
    }

    /// <summary>
    /// The effective diameters, in cm, over which AAPM Report 204 tabulates its conversion factors and so derived the fit:
    /// 8 to 45 cm for the 32 cm phantom (Table 1D: f = 2.76 at 8 cm, 0.71 at 45 cm) and 6 to 55 cm for the 16 cm phantom
    /// (Table 2D: 1.49 at 6 cm, 0.22 at 55 cm). Both ends are inside. Null for another phantom.
    /// </summary>
    public static (double Min, double Max)? SsdeFitRangeCm(int phantomCm) => phantomCm switch
    {
        32 => (8, 45),
        16 => (6, 55),
        _ => null
    };

    /// <summary>
    /// Conservative fetal dose for a CT scan whose range covers the uterus: approximately the CTDIvol (mGy). For a
    /// fetus outside the scanned range the dose is far lower (scatter only); use a dedicated method then.
    /// </summary>
    public static double FetalDoseFromCtMgy(double ctdiVolMgy)
    {
        RequirePositive(ctdiVolMgy, nameof(ctdiVolMgy));
        return ctdiVolMgy;
    }

    /// <summary>Fetal dose from the entrance dose and the fraction reaching the fetal depth (from depth-dose data for the beam): D = ESD × fraction.</summary>
    public static double FetalDoseFromEntranceMgy(double entranceDoseMgy, double depthDoseFraction)
    {
        RequirePositive(entranceDoseMgy, nameof(entranceDoseMgy));
        RequireFraction(depthDoseFraction, nameof(depthDoseFraction));
        return entranceDoseMgy * depthDoseFraction;
    }

    private static void RequireFraction(double value, string name)
    {
        if (double.IsNaN(value) || value <= 0 || value > 1)
            throw new ArgumentOutOfRangeException(name, value, "Enter a fraction greater than 0 and at most 1.");
    }

    private static void RequirePositive(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
            throw new ArgumentOutOfRangeException(name, value, "Enter a value greater than zero.");
    }

    private static void RequireAtLeastOne(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 1)
            throw new ArgumentOutOfRangeException(name, value, "A backscatter factor is at least 1.");
    }
}
