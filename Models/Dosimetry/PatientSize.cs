using System;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// A patient's size for the dose-against-size curve (B4.03): a diameter in mm and where it came from (<see cref="Source"/>: one of
/// <see cref="Wed"/>, <see cref="Effective"/>, <see cref="FromSsdeSource"/>).
/// </summary>
public sealed record PatientSize(double DiameterMm, string Source)
{
    /// <summary>The scanner's water-equivalent diameter (AAPM Report 220) in the dose report.</summary>
    public const string Wed = "WED";

    /// <summary>The scanner's effective diameter (AAPM Report 204, from the AP and lateral size) in the dose report.</summary>
    public const string Effective = "Effective diameter";

    /// <summary>The size the report's SSDE and CTDIvol imply, through the AAPM Report 204 conversion factor.</summary>
    public const string FromSsdeSource = "From SSDE";

    /// <summary>AAPM Report 204 (2011), the exponential fit f = a · exp(−b · D) of the SSDE conversion factor, 32 cm phantom (D in cm).</summary>
    public const double Body32A = 3.704369, Body32B = 0.03671937;

    /// <summary>The same fit for the 16 cm phantom.</summary>
    public const double Head16A = 1.874799, Head16B = 0.03871313;

    /// <summary>Sizes outside this range (cm) from an SSDE are not believed (AAPM 204's data run from about 8 to 45 cm).</summary>
    public const double MinCm = 5, MaxCm = 60;

    /// <summary>The diameter in cm.</summary>
    public double DiameterCm => DiameterMm / 10;

    /// <summary>
    /// The diameter that gives SSDE / CTDIvol = f(D) under the AAPM 204 fit for the CTDIvol phantom (32 cm when not given):
    /// D = ln(a / f) / b. The scanner may have used AAPM 220 (WED) or 204 (effective diameter) for its SSDE; either way this is the size
    /// the scanner used. Null when a value is missing or the size falls outside <see cref="MinCm"/>–<see cref="MaxCm"/>. AAPM Report 293's
    /// head SSDE uses another factor: a head size from SSDE is approximate.
    /// </summary>
    public static PatientSize? FromSsde(double? ssdeMgy, double? ctdivolMgy, int? phantomCm)
    {
        if (ssdeMgy is not > 0 || ctdivolMgy is not > 0) return null;
        double f = ssdeMgy.Value / ctdivolMgy.Value;
        var (a, b) = phantomCm == 16 ? (Head16A, Head16B) : (Body32A, Body32B);
        double d = Math.Log(a / f) / b;
        return double.IsFinite(d) && d is >= MinCm and <= MaxCm ? new PatientSize(d * 10, FromSsdeSource) : null;
    }
}
