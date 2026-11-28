using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Xray;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>WP-50 sweep A13: argument validation that must precede the arithmetic that uses the arguments.</summary>
public class SweepA13ValidationTests
{
    [Fact]
    public void SliceNoiseVariance_ZeroSubSlices_ThrowsArgumentOutOfRange_NotDivideByZero()
    {
        var variance = new Sinogram(new[] { 0.0 }, 4, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SupportGrid.SliceNoiseVariance(variance, UnitGeometry(4), null!, new ReconstructionGrid(8, 1.0), 0, 0, CancellationToken.None));
    }

    [Theory]
    [InlineData("abc", "1")]
    [InlineData("40", "1.2e")]
    [InlineData("40", "")]
    public void TungstenParse_NonNumericCell_ThrowsInvalidDataException_WithLineNumber(string kvp, string cell)
    {
        string line = kvp + "," + string.Join(",", Enumerable.Repeat(cell, TungstenSpectra.BinCount));
        var ex = Assert.Throws<InvalidDataException>(() => TungstenSpectra.Parse(new StringReader("# header\n" + line)));
        Assert.Contains("line 2", ex.Message);
    }
}
