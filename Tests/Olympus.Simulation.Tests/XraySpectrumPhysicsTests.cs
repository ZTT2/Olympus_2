using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 3.1 physics acceptance (explicit; run with <c>-- xUnit.Explicit=on</c>): fit, then check. For each IEC 61267 RQR quality the
/// aluminium filtration is fitted to the first HVL; two independent checks follow: the homogeneity coefficient and the RQT first HVL
/// after adding IEC's copper. Targets: IEC 61267 Tables 1 and 4 (RQR first HVL and h; RQT Cu and first HVL), the same numbers as
/// IAEA Radiology Physics Tables 21.2 and 21.4 (digest C-xray-physics.md §1 "Spectrum and tube").
/// </summary>
public class XraySpectrumPhysicsTests
{
    /// <summary>Anode angle of a general radiography tube for the RQR/RQT checks (IEC 61267 leaves it open; 12° is typical, digest C: 10-16°).</summary>
    private const int RadiographyAnodeAngleDeg = 12;

    private const double HomogeneityTolerance = 0.02;
    private const double RqtRelativeTolerance = 0.03;

    /// <summary>RQR name, kV, first HVL (mm Al), homogeneity coefficient; RQT name, added Cu (mm), RQT first HVL (mm Al).</summary>
    public static TheoryData<string, double, double, double, string, double, double> Qualities => new()
    {
        { "RQR 6", 80, 3.01, 0.69, "", 0.0, 0.0 },
        { "RQR 8", 100, 3.97, 0.68, "RQT 8", 0.20, 6.90 },
        { "RQR 9", 120, 5.00, 0.68, "RQT 9", 0.25, 8.40 },
        { "RQR 10", 150, 6.57, 0.72, "RQT 10", 0.30, 10.1 },
    };

    [Theory(Explicit = true)]
    [MemberData(nameof(Qualities))]
    public void Fitted_rqr_filtration_reproduces_homogeneity_and_rqt(string rqr, double kv, double hvl1, double h, string rqt, double cuMm, double rqtHvl1)
    {
        XraySpectrum raw = TungstenSpectra.Unfiltered(kv, RadiographyAnodeAngleDeg);
        double alMm = FitAluminium(raw, hvl1);
        XraySpectrum beam = raw.Filter(FilterMaterials.Aluminium, alMm);
        Assert.Equal(hvl1, beam.Hvl1Mm(), 6);
        double hMeasured = beam.HomogeneityCoefficient();
        string report = $"{rqr}: fitted {alMm:F3} mm Al; h {hMeasured:F3} (IEC {h:F2})";
        if (cuMm > 0.0)
        {
            double rqtMeasured = beam.Filter(FilterMaterials.Copper, cuMm).Hvl1Mm();
            report += $"; {rqt} HVL1 {rqtMeasured:F3} mm Al (IEC {rqtHvl1:F2}, {100.0 * (rqtMeasured / rqtHvl1 - 1.0):+0.0;-0.0} %)";
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "olympus-rqr-report.txt"), report + Environment.NewLine);
            Assert.True(Math.Abs(rqtMeasured / rqtHvl1 - 1.0) <= RqtRelativeTolerance, report);
        }
        else
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "olympus-rqr-report.txt"), report + Environment.NewLine);
        }
        Assert.True(Math.Abs(hMeasured - h) <= HomogeneityTolerance, report);
    }

    /// <summary>Aluminium thickness (mm) that gives <paramref name="targetHvl1Mm"/>; HVL1 rises monotonically with filtration (bisection).</summary>
    internal static double FitAluminium(XraySpectrum raw, double targetHvl1Mm)
    {
        double lo = 0.0, hi = 20.0;
        for (int i = 0; i < 60; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (raw.Filter(FilterMaterials.Aluminium, mid).Hvl1Mm() < targetHvl1Mm) lo = mid; else hi = mid;
        }
        return 0.5 * (lo + hi);
    }
}
