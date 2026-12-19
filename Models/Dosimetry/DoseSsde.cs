using System;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// The size conversion of AAPM Report 204 (2011; AAPM Report 220 gives the same conversion from the water-equivalent diameter): the
/// factor f that turns CTDIvol into the size-specific dose estimate, SSDE = f × CTDIvol, for a patient of a given effective diameter.
/// The fits f = a·exp(−b·d) are those of Report 204 Table 1 (d in cm; the report's range is 8 to 38 cm, used here to 45 cm), for the
/// 32 cm (body) and the 16 cm (head) CTDI phantom. Used to scale a limit stated for a standard-size patient to the size of the
/// patient imaged (B5.16): a patient of effective diameter d may receive a CTDIvol of f(standard) ÷ f(d) × the standard-size limit
/// for the same size-specific dose.
/// </summary>
public static class DoseSsde
{
    /// <summary>The report's coefficient a (32 cm phantom) and b in 1/cm.</summary>
    public const double A32 = 3.704369, B32 = 0.03671937, A16 = 1.874799, B16 = 0.03871313;

    /// <summary>The smallest and largest effective diameter the conversion is used for, cm.</summary>
    public const double MinDiameterCm = 8, MaxDiameterCm = 45;

    public const string Source = "Size conversion: AAPM Report 204 (2011) Table 1 fits, f = a·exp(−b·d) of the effective diameter d; Report 220 gives the same from the water-equivalent diameter.";

    /// <summary>The conversion factor for a patient of <paramref name="diameterCm"/> and the CTDI phantom (16 or 32 cm; anything else uses 32).</summary>
    public static double Factor(double diameterCm, int phantomCm = 32) =>
        phantomCm == 16 ? A16 * Math.Exp(-B16 * diameterCm) : A32 * Math.Exp(-B32 * diameterCm);

    /// <summary>The effective diameter whose conversion factor is <paramref name="factor"/> (the inverse of <see cref="Factor"/>); null outside 8 to 45 cm or for a non-positive factor.</summary>
    public static double? DiameterOf(double factor, int phantomCm = 32)
    {
        if (!(factor > 0) || !double.IsFinite(factor)) return null;
        var (a, b) = phantomCm == 16 ? (A16, B16) : (A32, B32);
        var d = Math.Log(a / factor) / b;
        return d is >= MinDiameterCm and <= MaxDiameterCm ? d : null;
    }

    /// <summary>The effective diameter implied by a study's reported SSDE and CTDIvol (their ratio is the scanner's f); null when either is missing or the ratio is not a plausible size.</summary>
    public static double? DiameterFrom(double? ssdeMgy, double? ctdivolMgy, int? phantomCm) =>
        ssdeMgy is > 0 && ctdivolMgy is > 0 ? DiameterOf(ssdeMgy.Value / ctdivolMgy.Value, phantomCm ?? 32) : null;

    /// <summary>The CTDIvol a patient of <paramref name="diameterCm"/> may receive for the size-specific dose a standard-size patient gets at <paramref name="standardLimitMgy"/>.</summary>
    public static double ScaledLimit(double standardLimitMgy, double standardDiameterCm, double diameterCm, int phantomCm = 32) =>
        standardLimitMgy * Factor(standardDiameterCm, phantomCm) / Factor(diameterCm, phantomCm);
}
