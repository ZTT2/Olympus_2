namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// The parts of the row push (<see cref="CtLesions.Displace"/>) that the CT head and the MR head share (D204): the row maps' record and
/// the squeeze and sulcal-effacement weights a resampled row uses.
/// </summary>
public static partial class CtLesions
{
    /// <summary>The row maps of <see cref="DisplacementMaps"/> (rows indexed k·Ny + j; segment from <c>Walls[2r]</c> to <c>Walls[2r + 1]</c>).</summary>
    internal sealed record RowDisplacement(int[] Walls, float[]?[] Shift, float[]?[] Gap, byte[] Sides);

    /// <summary>How much a voxel at <paramref name="t"/> of a row resampled from <paramref name="s"/> (source positions) is compressed (0–1), or the gap.</summary>
    internal static double Squeeze(double[] s, int n, int t, double gap)
    {
        double ds = n < 3 ? 1 : t == 0 ? s[1] - s[0] : t == n - 1 ? s[n - 1] - s[n - 2] : 0.5 * (s[t + 1] - s[t - 1]);
        return Math.Max(ds > 1 ? 1 - 1 / ds : 0, gap);
    }

    /// <summary>Weight (0–1) pulling CSF towards cortex at a voxel squeezed by <paramref name="squeeze"/>, source position <paramref name="src"/>: within ~2 cm of the pushed surface.</summary>
    internal static double Effacement(double squeeze, double src, int n, double dx, bool left, bool right)
    {
        double depth = Math.Min(left ? (n - 1 - src) * dx : double.MaxValue, right ? src * dx : double.MaxValue);
        return Math.Clamp(squeeze / 0.5, 0, 1) * (1 - SmoothStep(15.0, 30.0, depth));
    }
}
