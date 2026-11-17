using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// The anti-scatter grid of a CT arc detector as a <see cref="ScatterAcceptance"/>: a focused one-dimensional grid whose septa are
/// planes through the focal spot's vertical line, one per channel (lamellae along z, separating channels). A photon reaching coarse bin
/// b along u is resolved in the bin centre's in-plane focal direction n_b and the in-plane tangent a_b: the angle across the septa is
/// tan θ = (u·a_b)/(u·n_b) (along them, tan ψ = u_z/(u·n_b)). The transmission is the grid's geometric limit (opaque septa, clear
/// interspace; <see cref="AntiScatterGrid.ScatterTransmission"/> without an energy): T = max(0, d − h·|tan θ|)/D, independent of ψ.
/// A primary photon (u = n_b) gets the open fraction d/D, as the projector's primary does. The geometric limit is used because the
/// acceptance has no photon energy and the generic tungsten lamellae (0.1 mm × 20 mm) are opaque at CT energies for every angle that
/// crosses a septum (≥ 1.9 mm of tungsten at the first crossing, θ ≤ 3°); the angle is taken at the bin centre (the forced detection
/// scores at the bin centre).
/// </summary>
public static class GridAcceptance
{
    /// <summary>The acceptance of <paramref name="grid"/> on <paramref name="detector"/> (per-bin focal directions precomputed).</summary>
    public static ScatterAcceptance For(ArcScatterDetector detector, AntiScatterGrid grid)
    {
        ArgumentNullException.ThrowIfNull(detector);
        ArgumentNullException.ThrowIfNull(grid);
        (double[] nx, double[] ny) = FocalDirections(detector);
        double d = grid.InterspaceWidthMm, h = grid.HeightMm, period = grid.PeriodMm;
        return (bin, u) =>
        {
            double along = u.X * nx[bin] + u.Y * ny[bin];
            if (!(along > 0)) return 0.0;
            double across = -u.X * ny[bin] + u.Y * nx[bin];
            return Math.Max(0.0, d - h * Math.Abs(across / along)) / period;
        };
    }

    /// <summary>Per bin of <paramref name="detector"/>, the unit in-plane direction (x, y) from the focal spot to the bin centre (shared with the GPU twin).</summary>
    internal static (double[] Nx, double[] Ny) FocalDirections(ArcScatterDetector detector)
    {
        ArgumentNullException.ThrowIfNull(detector);
        int bins = detector.BinCount;
        var nx = new double[bins];
        var ny = new double[bins];
        Vec3 s = detector.SourceMm;
        for (int b = 0; b < bins; b++)
        {
            Vec3 c = detector.Centre(b);
            double dx = c.X - s.X, dy = c.Y - s.Y, len = Math.Sqrt(dx * dx + dy * dy);
            nx[b] = dx / len;
            ny[b] = dy / len;
        }
        return (nx, ny);
    }
}
