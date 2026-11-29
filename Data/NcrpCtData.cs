using System.Collections.Generic;

namespace Olympus_2.Data;

/// <summary>
/// NCRP Report No. 147 (2004), Section 5.6 — CT scanner shielding by the DLP method.
///
///   K¹sec(head) = κ_head · DLP_head               κ_head = 9 × 10⁻⁵ cm⁻¹ (16 cm head phantom, periphery)
///   K¹sec(body) = 1.2 · κ_body · DLP_body         κ_body = 3 × 10⁻⁴ cm⁻¹ (32 cm body phantom, periphery);
///                                                 1.2 because the body DLP is based on the weighted CTDI
///
/// secondary air kerma per procedure at 1 m from the isocentre. Table 5.2 typical DLPs: head 1200 mGy·cm
/// (CTDIvol 60 mGy × 20 cm), body 550 mGy·cm (average of chest 525, abdomen 625, pelvis 500). NCRP's
/// worked example multiplies by 1.4 for 40 % of procedures scanned with and without contrast.
///
/// Transmission of CT scanner secondary radiation (Simpkin, Health Phys 58, 1990; NCRP 147 Appendix A)
/// fitted to the Archer equation, x in mm, for lead and standard-weight concrete at 120 and 140 kVp.
///
/// Values as quoted in AAPM meeting material on NCRP 147 CT shielding (Shearer, 2007 Summer School;
/// Stevens, 2007 Summer School; AMOS lectures) and the 2003 RadSafe posting of the NCRP draft
/// coefficients. To be confirmed against the published report (listed in the shielding plan).
/// </summary>
public static class NcrpCtData
{
    public const double KappaHead = 9e-5;   // cm⁻¹
    public const double KappaBody = 3e-4;   // cm⁻¹
    public const double BodyFactor = 1.2;

    /// <summary>NCRP 147 Table 5.2 typical DLP per procedure (mGy·cm).</summary>
    public const double TypicalHeadDlp = 1200;
    public const double TypicalBodyDlp = 550;

    /// <summary>NCRP 147 worked example: 40 % of procedures scanned with and without contrast (× 1.4).</summary>
    public const double TypicalContrastRepeatPercent = 40;

    public const int DefaultKvp = 120;
    public static readonly int[] KvpValues = { 120, 140 };

    public const string Citation = "NCRP 147 §5.6 (CT scatter, Simpkin 1990)";

    public readonly record struct Fit(double Alpha, double Beta, double Gamma);

    /// <summary>(kVp, material) → α (mm⁻¹), β (mm⁻¹), γ for CT scanner secondary radiation.</summary>
    public static readonly IReadOnlyDictionary<(int Kvp, string Material), Fit> Fits = new Dictionary<(int, string), Fit>
    {
        [(120, "Lead")] = new(2.246, 5.73, 0.547),
        [(140, "Lead")] = new(2.009, 3.99, 0.342),
        [(120, "Concrete")] = new(0.0383, 0.0142, 0.658),
        [(140, "Concrete")] = new(0.0336, 0.0122, 0.519),
    };

    /// <summary>The fit for a kVp and material, matching the material by its exact spelling (<see cref="ShieldingMaterials"/>).</summary>
    public static Fit? Get(int kvp, string? material) =>
        ShieldingMaterials.IsListed(material) && Fits.TryGetValue((kvp, material!), out var f) ? f : null;

    /// <summary>K¹sec per head procedure at 1 m (mGy), before the contrast allowance.</summary>
    public static double HeadKermaPerProcedure(double dlp) => KappaHead * dlp;

    /// <summary>K¹sec per body procedure at 1 m (mGy), before the contrast allowance.</summary>
    public static double BodyKermaPerProcedure(double dlp) => BodyFactor * KappaBody * dlp;

    /// <summary>The contrast allowance 1 + f for a percentage f of procedures scanned with and without contrast.</summary>
    public static double ContrastFactor(double? percent) => 1 + (percent is > 0 ? percent.Value / 100 : 0);
}
