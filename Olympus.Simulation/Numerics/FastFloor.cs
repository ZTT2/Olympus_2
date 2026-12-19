using System.Runtime.CompilerServices;

namespace Olympus.Simulation.Numerics;

/// <summary>
/// <c>(int)Math.Floor(x)</c> without the rounding instruction: the JIT (x64, .NET 10) writes <c>vroundsd</c> into a register whose old
/// upper half it does not clear, which chains each iteration of a hot loop to the previous one's last result (the FBP backprojection
/// ran at about 30 cycles a pixel per view). Truncation goes through an integer register and has no such dependency.
/// </summary>
internal static class FastFloor
{
    /// <summary>
    /// The same int as <c>(int)Math.Floor(x)</c> for every x whose floor is an int, so <c>x - FastFloor.ToInt(x)</c> is
    /// <c>x - Math.Floor(x)</c> bit for bit there; NaN gives 0 and an x beyond the int range gives an int at the same end of the range or
    /// the other (as saturated), so callers must keep their range check on the result.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ToInt(double x)
    {
        int i = (int)x; // toward zero (saturating)
        return x < i ? i - 1 : i;
    }
}
