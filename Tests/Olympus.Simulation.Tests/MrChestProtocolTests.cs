using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

/// <summary>The 1.5 T chest protocol (D268).</summary>
public class MrChestProtocolTests
{
    [Fact]
    public void The_chest_protocol_covers_the_chest_with_the_panels_thicknesses()
    {
        MrProtocol p = MrProtocols.Chest1p5T(250);
        Assert.Equal(1.5, p.FieldTesla);
        Assert.Equal(["T1 3D GRE", "T2 FS FSE", "DWI"], p.Series.Select(s => s.Name).ToArray());
        MrSeries t1 = p.Series[0], t2 = p.Series[1];
        Assert.True(t1.ThreeDimensional && t1.SliceThicknessMm == 4 && t1.Slices * t1.SliceSpacingMm >= 250);
        Assert.True(t2.SliceThicknessMm == 5 && t2.Slices * t2.SliceSpacingMm >= 250);
        Assert.All(p.Series, s => Assert.Contains("Biederer", s.Source, StringComparison.Ordinal));
        Assert.All(p.Series, s => Assert.Equal((400.0, 320.0), (s.ReadoutFovMm, s.PhaseFovMm)));
        Assert.Throws<ArgumentOutOfRangeException>(() => MrProtocols.Chest1p5T(0));
    }
}