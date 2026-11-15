using Olympus.Simulation.Rng;

namespace Olympus.Simulation.Tests;

public class PhiloxTests
{
    // Known-answer vectors from the Random123 distribution (kat_vectors, philox4x32 10 rounds).
    [Theory]
    [InlineData(0u, 0u, 0u, 0u, 0u, 0u, 0x6627e8d5u, 0xe169c58du, 0xbc57ac4cu, 0x9b00dbd8u)]
    [InlineData(0xffffffffu, 0xffffffffu, 0xffffffffu, 0xffffffffu, 0xffffffffu, 0xffffffffu, 0x408f276du, 0x41c83b0eu, 0xa20bc7c6u, 0x6d5451fdu)]
    [InlineData(0x243f6a88u, 0x85a308d3u, 0x13198a2eu, 0x03707344u, 0xa4093822u, 0x299f31d0u, 0xd16cfe09u, 0x94fdccebu, 0x5001e420u, 0x24126ea1u)]
    public void Block_MatchesRandom123KnownAnswers(uint c0, uint c1, uint c2, uint c3, uint k0, uint k1,
        uint e0, uint e1, uint e2, uint e3)
    {
        var b = Philox4x32.Block(c0, c1, c2, c3, k0, k1);
        Assert.Equal(new PhiloxBlock(e0, e1, e2, e3), b);
    }

    [Fact]
    public void MulHiLo16_EqualsBigMul_ForEdgeCasesAndRandomValues()
    {
        uint[] edges = [0u, 1u, 0xFFFFu, 0x10000u, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu, 0xD2511F53u, 0xCD9E8D57u];
        foreach (uint a in edges)
            foreach (uint b in edges)
                AssertMul(a, b);

        var rng = new System.Random(20240607);
        for (int i = 0; i < 100_000; i++)
            AssertMul((uint)rng.NextInt64(0, 1L << 32), (uint)rng.NextInt64(0, 1L << 32));
    }

    private static void AssertMul(uint a, uint b)
    {
        ulong hi = Math.BigMul((ulong)a, (ulong)b, out ulong lo);
        Assert.Equal(0UL, hi); // a 32x32 product fits in 64 bits
        var (h, l) = Philox4x32.MulHiLo16(a, b);
        Assert.Equal((uint)(lo >> 32), h);
        Assert.Equal((uint)lo, l);
    }

    [Fact]
    public void UnitConversions_StayInHalfOpenRangeZeroToOne()
    {
        Assert.True(Philox4x32.ToUnitFloat(0u) > 0f);
        Assert.Equal(1f, Philox4x32.ToUnitFloat(uint.MaxValue));
        Assert.True(Philox4x32.ToUnitDouble(0u) > 0.0);
        Assert.Equal(1.0, Philox4x32.ToUnitDouble(uint.MaxValue));
        Assert.True(Philox4x32.ToUnitDouble(0u, 0u) > 0.0);
        Assert.Equal(1.0, Philox4x32.ToUnitDouble(uint.MaxValue, uint.MaxValue));
    }

    [Fact]
    public void Stream_IsDeterministicAndStreamsDiffer()
    {
        var a = new PhiloxStream(42, 7);
        var b = new PhiloxStream(42, 7);
        var c = new PhiloxStream(42, 8);
        bool anyDifferent = false;
        for (int i = 0; i < 20; i++)
        {
            uint x = a.NextUInt32();
            Assert.Equal(x, b.NextUInt32());
            anyDifferent |= x != c.NextUInt32();
        }
        Assert.True(anyDifferent);
    }

    [Fact]
    public void Stream_FirstWordsAreTheBlockWords()
    {
        var s = new PhiloxStream(0, 0);
        Assert.Equal(0x6627e8d5u, s.NextUInt32());
        Assert.Equal(0xe169c58du, s.NextUInt32());
        Assert.Equal(0xbc57ac4cu, s.NextUInt32());
        Assert.Equal(0x9b00dbd8u, s.NextUInt32());
        var next = Philox4x32.Block(1, 0, 0, 0, 0, 0);
        Assert.Equal(next.X0, s.NextUInt32());
    }

    [Fact]
    public void Stream_DoublesHaveUniformMean()
    {
        var s = new PhiloxStream(123, 1);
        const int n = 200_000;
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            double u = s.NextDouble();
            Assert.InRange(u, double.Epsilon, 1.0);
            sum += u;
        }
        Assert.InRange(sum / n, 0.495, 0.505); // sigma of the mean is 0.00065
    }
}
