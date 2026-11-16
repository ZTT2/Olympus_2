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
        (uint k0, uint k1) = Philox4x32.Key(0, PhiloxDomain.General);
        PhiloxBlock first = Philox4x32.Block(0, 0, 0, 0, k0, k1);
        Assert.Equal(first.X0, s.NextUInt32());
        Assert.Equal(first.X1, s.NextUInt32());
        Assert.Equal(first.X2, s.NextUInt32());
        Assert.Equal(first.X3, s.NextUInt32());
        var next = Philox4x32.Block(1, 0, 0, 0, k0, k1);
        Assert.Equal(next.X0, s.NextUInt32());
    }

    /// <summary>Every purpose has its own key: with the same seed and counters, no two purposes draw the same words (finding 5).</summary>
    [Theory]
    [InlineData(0UL)]
    [InlineData(7UL)]
    [InlineData(0x9E3779B97F4A7C15UL)]
    public void Purposes_with_the_same_seed_and_counters_draw_different_words(ulong seed)
    {
        PhiloxDomain[] domains = Enum.GetValues<PhiloxDomain>();
        Assert.Equal(domains.Length, domains.Select(d => Philox4x32.Key(seed, d)).Distinct().Count());
        var words = domains.Select(d => new PhiloxStream(seed, 3, d).NextUInt32()).ToArray();
        Assert.Equal(words.Length, words.Distinct().Count());
        // the transport's value-type stream draws the same words as the stream of its domain, and other domains differ
        var scatter = new Olympus.Simulation.Physics.Transport.TransportRandom(seed, 3, PhiloxDomain.MonteCarloScatter);
        var dose = new Olympus.Simulation.Physics.Transport.TransportRandom(seed, 3, PhiloxDomain.Dose);
        var reference = new PhiloxStream(seed, 3, PhiloxDomain.MonteCarloScatter);
        double expected = reference.NextDouble();
        Assert.Equal(expected, scatter.Next());
        Assert.NotEqual(expected, dose.Next());
        // the noise draws: the same ray and seed with the noise key differ from the general key
        (uint n0, uint n1) = Philox4x32.Key(seed, PhiloxDomain.Noise);
        (uint g0, uint g1) = Philox4x32.Key(seed, PhiloxDomain.General);
        Assert.NotEqual(Philox4x32.Block(0, 5, 6, 7, n0, n1), Philox4x32.Block(0, 5, 6, 7, g0, g1));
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
