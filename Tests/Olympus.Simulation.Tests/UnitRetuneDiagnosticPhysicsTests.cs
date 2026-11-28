using System.Globalization;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Tests.CtTestHelpers;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Diagnostic (explicit, no assertion): the Phase 5 retune of the nominal generic-ct-64@1 bowties. Sweeps the body and head bowtie
/// centre thickness and cap and reports the HVL at the isocentre (80/120/140 kV) and the 120 kV CTDI periphery/centre ratio and CTDIw
/// at a tube output factor of 1. Report: %TEMP%/olympus-unit-retune-report.txt (appended).
/// </summary>
public class UnitRetuneDiagnosticPhysicsTests
{
    private static readonly string Report = Path.Combine(Path.GetTempPath(), "olympus-unit-retune-report.txt");

    private static SimulatedUnitDefinition With(string bowtie, double centre, double cap, double diameter)
    {
        CtUnitParameters ct = Unit.Ct!;
        return Unit with
        {
            Ct = ct with
            {
                Source = ct.Source with { TubeOutputFactor = 1.0 },
                Bowties = ct.Bowties.Select(b => b.Name == bowtie ? b with { CentreThicknessMm = centre, MaxThicknessMm = cap, CompensatedWaterDiameterMm = diameter } : b).ToList(),
            },
        };
    }

    [Fact(Explicit = true)]
    public void Sweep_bowtie_profiles()
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        CancellationToken ct = TestContext.Current.CancellationToken;
        var lines = new List<string>();
        foreach (double centre in new[] { 2.0, 2.5, 3.0, 3.5, 4.0 })
        {
            SimulatedUnitDefinition u = With("body", centre, 30, 320);
            string hvl = string.Join(" / ", new[] { 80.0, 100.0, 120.0, 140.0 }.Select(kv => CtBeam.ForUnit(u, kv, "body").AtIsocentre.Hvl1Mm().ToString("F3", c)));
            lines.Add(string.Create(c, $"body centre {centre} mm: HVL 80/100/120/140 = {hvl} mm Al; air kerma at 1 m after the centre (120 kV) {TubeOutput.AirKermaMilliGrayPerMasAt1m(CtBeam.ForUnit(u, 120, "body").AtIsocentre):F4} mGy/mAs"));
        }
        foreach (double centre in new[] { 2.5, 3.0 })
            foreach (double cap in new[] { 12.0, 14.0, 16.0, 18.0 })
            {
                CtdiMeasurement m = CtdiDose.Measure(With("body", centre, cap, 320), 120, "body", CtdiPhantomSize.Body32, new CtdiDoseOptions(), null, ct);
                lines.Add(string.Create(c, $"body centre {centre} cap {cap}: peri/centre {m.PeripheryToCentre:F3}, CTDIw {m.CtdiwMGyPerMas:F4}, air {m.FreeInAir.MGyPerMas:F4} mGy/mAs"));
            }
        foreach (double centre in new[] { 1.5, 2.5 })
            foreach (double cap in new[] { 4.0, 6.0, 8.0, 10.0 })
            {
                CtdiMeasurement m = CtdiDose.Measure(With("head", centre, Math.Max(cap, centre), 160), 120, "head", CtdiPhantomSize.Head16, new CtdiDoseOptions(), null, ct);
                lines.Add(string.Create(c, $"head centre {centre} cap {cap}: peri/centre {m.PeripheryToCentre:F3}, CTDIw {m.CtdiwMGyPerMas:F4}, air {m.FreeInAir.MGyPerMas:F4} mGy/mAs"));
            }
        File.AppendAllLines(Report, lines);
    }
}
