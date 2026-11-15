using System.Diagnostics;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Explicit CTDI checks of the dose run on the generic 64-slice unit (120 kV, 64 × 0.625 = 40 mm, one axial rotation), against the
/// lead's digest B §2: V4 periphery/centre CTDI100 1.99 (body) and 1.08 (head) ± 15 % (ICRU 87 §4.2.6); V1 CTDI100 / equilibrium at the
/// body centre 0.60 ± 0.05 (AAPM 96 §3.7, ICRU 87; 450 mm phantom, AAPM 111 §2.A); V5/V6 normalised CTDIw 0.083–0.096 mGy/mAs (body,
/// AAPM 96 Table 1) and 0.14–0.24 mGy/mAs (head; AAPM 96 and the user's scanners 0.144, 0.187) ± 20 %. Results to
/// %TEMP%/olympus-ct-dose-report.txt (appended).
/// </summary>
public class CtdiPhysicsTests
{
    private const double Kv = 120.0;
    private static readonly string Report = Path.Combine(Path.GetTempPath(), "olympus-ct-dose-report.txt");

    private static void Log(string line) => File.AppendAllLines(Report, [line]);

    private static string Describe(CtdiMeasurement m, TimeSpan time)
    {
        string peri = string.Join(", ", m.Periphery.Select((p, i) => FormattableString.Invariant($"{CtdiPhantoms.HoleNames[i + 1]}h {p.MGyPerMas:F4}")));
        return FormattableString.Invariant(
            $"{Ctdi.Label(m.Phantom)} {m.Kv:0} kV {m.Bowtie} bowtie, NT {m.TotalCollimationMm} mm, {m.Histories:N0} histories, {time.TotalSeconds:F0} s: centre {m.Centre.MGyPerMas:F4} ± {m.Centre.RelativeError:P1}, periphery {peri} (mean {m.PeripheryMeanMGyPerMas:F4}), peri/centre {m.PeripheryToCentre:F3}, CTDIw {m.CtdiwMGyPerMas:F4} mGy/mAs, free in air {m.FreeInAir.MGyPerMas:F4} ± {m.FreeInAir.RelativeError:P1}, CTDIw/air {m.CtdiwMGyPerMas / m.FreeInAir.MGyPerMas:F3}");
    }

    [Fact(Explicit = true)]
    public void Body_phantom_periphery_to_centre_and_normalised_ctdiw()
    {
        var sw = Stopwatch.StartNew();
        CtdiMeasurement m = CtdiDose.Measure(Unit, Kv, "body", CtdiPhantomSize.Body32, new CtdiDoseOptions(), null, TestContext.Current.CancellationToken);
        Log(Describe(m, sw.Elapsed));
        Assert.True(m.Centre.RelativeError < 0.02, $"centre error {m.Centre.RelativeError:P1}");
        Assert.InRange(m.PeripheryToCentre, 1.99 * 0.85, 1.99 * 1.15);
        Assert.InRange(m.CtdiwMGyPerMas, 0.083 * 0.8, 0.096 * 1.2);
    }

    [Fact(Explicit = true)]
    public void Head_phantom_periphery_to_centre_and_normalised_ctdiw()
    {
        var sw = Stopwatch.StartNew();
        CtdiMeasurement m = CtdiDose.Measure(Unit, Kv, "head", CtdiPhantomSize.Head16, new CtdiDoseOptions(), null, TestContext.Current.CancellationToken);
        Log(Describe(m, sw.Elapsed));
        Assert.True(m.Centre.RelativeError < 0.02, $"centre error {m.Centre.RelativeError:P1}");
        Assert.InRange(m.PeripheryToCentre, 1.08 * 0.85, 1.08 * 1.15);
        Assert.InRange(m.CtdiwMGyPerMas, 0.14 * 0.8, 0.24 * 1.2);
    }

    /// <summary>
    /// Diagnostic (no assertion): the same measurements with the bowtie's cap lowered (6 mm = flat, its centre thickness at every fan
    /// angle), to show how much of the periphery/centre ratio the generic unit's fully compensating 30 mm bowtie takes away.
    /// </summary>
    [Fact(Explicit = true)]
    public void Diagnostic_periphery_to_centre_against_the_bowtie_cap()
    {
        CtUnitParameters ct = Unit.Ct!;
        foreach (double cap in new[] { 6.0, 12.0, 18.0 })
        {
            SimulatedUnitDefinition variant = Unit with { Ct = ct with { Bowties = ct.Bowties.Select(b => b with { MaxThicknessMm = cap }).ToList() } };
            foreach ((string bowtie, CtdiPhantomSize size) in new[] { ("body", CtdiPhantomSize.Body32), ("head", CtdiPhantomSize.Head16) })
            {
                var sw = Stopwatch.StartNew();
                CtdiMeasurement m = CtdiDose.Measure(variant, Kv, bowtie, size, new CtdiDoseOptions(), null, TestContext.Current.CancellationToken);
                Log(FormattableString.Invariant($"BOWTIE CAP {cap} mm (diagnostic) ") + Describe(m, sw.Elapsed));
            }
        }
    }

    [Fact(Explicit = true)]
    public void Body_centre_ctdi100_is_about_0_6_of_equilibrium_on_the_450_mm_phantom()
    {
        var sw = Stopwatch.StartNew();
        CtdiProfile p = CtdiDose.Profile(Unit, Kv, "body", CtdiPhantoms.BuildLongBody(), CtdiPhantoms.BodyDiameterMm, CtdiPhantoms.LongLengthMm,
            new CtdiDoseOptions { Batches = 1024, VoxelMm = 2.0 }, TestContext.Current.CancellationToken);
        double half = CtdiPhantoms.ChamberLengthMm / 2, all = CtdiPhantoms.LongLengthMm / 2;
        double centre = p.Integral(0, half) / p.Integral(0, all);
        // four-hole symmetry: the peripheral holes see the same rotation-averaged profile, so their mean is the peripheral estimate
        double peri100 = Enumerable.Range(1, 4).Average(h => p.Integral(h, half)), periAll = Enumerable.Range(1, 4).Average(h => p.Integral(h, all));
        double centreEq = p.Integral(0, all);
        Log(FormattableString.Invariant(
            $"CTDI100/equilibrium (450 mm body, {Kv:0} kV, NT {p.TotalCollimationMm} mm, {sw.Elapsed.TotalSeconds:F0} s): centre {centre:F3} (CTDI100 {p.Integral(0, half):F4}, ∫±225 {centreEq:F4} mGy/mAs), periphery {peri100 / periAll:F3} (CTDI100 {peri100:F4}, ∫±225 {periAll:F4}); equilibrium peri/centre {periAll / centreEq:F3}; centre H(L) at 100/200/300/450 mm: {p.Integral(0, 50) / centreEq:F3}/{p.Integral(0, 100) / centreEq:F3}/{p.Integral(0, 150) / centreEq:F3}/1"));
        Assert.InRange(centre, 0.55, 0.65);
    }
}
