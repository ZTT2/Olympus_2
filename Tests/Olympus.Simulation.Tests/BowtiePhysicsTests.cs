using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 3.1b physics acceptance (explicit): first HVL free in air at the isocentre (central ray through the body-bowtie centre) of
/// generic-ct-64@1 within the ICRU 87 Table 5.1 ranges over four scanners (digest B-ct-dose.md §1: 80 kV 4.6-6.2, 120 kV 6.7-8.7,
/// 140 kV 8.6-9.7 mm Al).
/// </summary>
public class BowtiePhysicsTests
{
    [Theory(Explicit = true)]
    [InlineData(80.0, 4.6, 6.2)]
    [InlineData(120.0, 6.7, 8.7)]
    [InlineData(140.0, 8.6, 9.7)]
    public void Hvl_at_isocentre_is_inside_the_icru_87_range(double kv, double minMm, double maxMm)
    {
        double hvl = CtBeam.ForUnit(BuiltInDefinitions.Units.Get("generic-ct-64@1"), kv).AtIsocentre.Hvl1Mm();
        Assert.True(hvl >= minMm && hvl <= maxMm, $"HVL1 at {kv} kV is {hvl:F3} mm Al; ICRU 87 range {minMm}-{maxMm}.");
    }
}
