namespace Olympus.Simulation.Rng;

/// <summary>Four 32-bit words produced by one Philox4x32 block.</summary>
public readonly record struct PhiloxBlock(uint X0, uint X1, uint X2, uint X3);

/// <summary>
/// Philox4x32-10 counter-based generator (Salmon, Moraes, Dror, Shaw, "Parallel random numbers: as easy as 1, 2, 3", SC11).
/// A block is a pure function of (counter, key), so any thread or GPU lane can draw independently.
/// </summary>
public static class Philox4x32
{
    /// <summary>Number of rounds; 10 is the standard Crush-resistant setting (Salmon et al. 2011).</summary>
    public const int Rounds = 10;

    // Round multipliers and key-schedule increments from Random123 (philox.h).
    private const uint MultiplierA = 0xD2511F53u;
    private const uint MultiplierB = 0xCD9E8D57u;
    private const uint KeyBumpA = 0x9E3779B9u; // golden ratio
    private const uint KeyBumpB = 0xBB67AE85u; // sqrt(3) - 1

    private const double TwoPowMinus24 = 1.0 / 16777216.0;
    private const double TwoPowMinus32 = 1.0 / 4294967296.0;
    private const double TwoPowMinus53 = 1.0 / 9007199254740992.0;

    /// <summary>Computes one Philox4x32-10 block from a 128-bit counter and a 64-bit key.</summary>
    public static PhiloxBlock Block(uint c0, uint c1, uint c2, uint c3, uint k0, uint k1)
    {
        for (int round = 0; round < Rounds; round++)
        {
            ulong p0 = (ulong)MultiplierA * c0;
            ulong p1 = (ulong)MultiplierB * c2;
            uint hi0 = (uint)(p0 >> 32), lo0 = (uint)p0;
            uint hi1 = (uint)(p1 >> 32), lo1 = (uint)p1;
            c0 = hi1 ^ c1 ^ k0;
            c1 = lo1;
            c2 = hi0 ^ c3 ^ k1;
            c3 = lo0;
            k0 += KeyBumpA;
            k1 += KeyBumpB;
        }
        return new PhiloxBlock(c0, c1, c2, c3);
    }

    /// <summary>
    /// 32x32 to 64-bit multiply built from 16-bit halves only (no 64-bit integers), the form the WGSL shader must use.
    /// Returns the high and low 32 bits of a * b.
    /// </summary>
    internal static (uint Hi, uint Lo) MulHiLo16(uint a, uint b)
    {
        uint a0 = a & 0xFFFFu, a1 = a >> 16;
        uint b0 = b & 0xFFFFu, b1 = b >> 16;
        uint p00 = a0 * b0, p01 = a0 * b1, p10 = a1 * b0, p11 = a1 * b1;
        uint mid = (p00 >> 16) + (p01 & 0xFFFFu) + (p10 & 0xFFFFu); // < 3 * 2^16, no overflow
        uint lo = (p00 & 0xFFFFu) | (mid << 16);
        uint hi = p11 + (p01 >> 16) + (p10 >> 16) + (mid >> 16);
        return (hi, lo);
    }

    /// <summary>Maps a 32-bit word to a float in (0, 1] using its top 24 bits (exactly representable).</summary>
    public static float ToUnitFloat(uint u) => (float)(((u >> 8) + 1) * TwoPowMinus24);

    /// <summary>Maps a 32-bit word to a double in (0, 1] with 32-bit resolution.</summary>
    public static double ToUnitDouble(uint u) => ((double)u + 1.0) * TwoPowMinus32;

    /// <summary>Maps two 32-bit words to a double in (0, 1] with 53-bit resolution.</summary>
    public static double ToUnitDouble(uint hi, uint lo)
    {
        ulong top53 = (((ulong)hi << 32) | lo) >> 11;
        return (top53 + 1UL) * TwoPowMinus53;
    }
}

/// <summary>Sequential draws from one Philox stream: key = seed, counter = (block index, stream id).</summary>
public sealed class PhiloxStream
{
    private const int WordsPerBlock = 4;

    private readonly uint _k0, _k1, _stream0, _stream1;
    private ulong _blockIndex;
    private PhiloxBlock _block;
    private int _next = WordsPerBlock; // forces a refill on first draw

    /// <summary>Creates a stream; distinct (seed, streamId) pairs give statistically independent sequences.</summary>
    public PhiloxStream(ulong seed, ulong streamId)
    {
        _k0 = (uint)seed;
        _k1 = (uint)(seed >> 32);
        _stream0 = (uint)streamId;
        _stream1 = (uint)(streamId >> 32);
    }

    /// <summary>Next raw 32-bit word.</summary>
    public uint NextUInt32()
    {
        if (_next == WordsPerBlock)
        {
            _block = Philox4x32.Block((uint)_blockIndex, (uint)(_blockIndex >> 32), _stream0, _stream1, _k0, _k1);
            _blockIndex++;
            _next = 0;
        }
        return _next++ switch
        {
            0 => _block.X0,
            1 => _block.X1,
            2 => _block.X2,
            _ => _block.X3,
        };
    }

    /// <summary>Next double in (0, 1] with 53-bit resolution (never 0, so log(u) is safe).</summary>
    public double NextDouble()
    {
        uint hi = NextUInt32();
        uint lo = NextUInt32();
        return Philox4x32.ToUnitDouble(hi, lo);
    }

    /// <summary>Next float in (0, 1].</summary>
    public float NextFloat() => Philox4x32.ToUnitFloat(NextUInt32());
}
