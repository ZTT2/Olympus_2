namespace Olympus.Simulation.Rng;

/// <summary>
/// <c>Philox4x32.ToUnitFloat</c>, as a static extension member (tests still write <c>Philox4x32.ToUnitFloat(u)</c>): the float form of
/// the unit mapping that the WGSL shader uses. Only a test calls it, so it moved out of the library unchanged (WP-61).
/// </summary>
public static class PhiloxUnitFloat
{
    private const double TwoPowMinus24 = 1.0 / 16777216.0;

    extension(Philox4x32)
    {
        /// <summary>Maps a 32-bit word to a float in (0, 1] using its top 24 bits (exactly representable).</summary>
        public static float ToUnitFloat(uint u) => (float)(((u >> 8) + 1) * TwoPowMinus24);
    }
}
