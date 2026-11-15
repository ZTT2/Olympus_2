using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>An in-plane disc of a closed-form test object: centre (mm, scanner frame), radius (mm) and attenuation added to what lies under it (1/mm).</summary>
internal readonly record struct Disc(double X, double Y, double RadiusMm, double MuPerMm);

/// <summary>Closed-form fan- and parallel-beam sinograms of disc phantoms (the analytic seam of the FBP tests) and image ROI helpers.</summary>
internal static class CtTestHelpers
{
    public static readonly SimulatedUnitDefinition Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");

    public static FanBeamGeometry UnitGeometry(int views)
    {
        FanBeamGeometry u = FanBeamGeometry.FromUnit(Unit);
        return new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, u.QuarterDetectorOffset, views, u.FocalSpotFwhmMm);
    }

    /// <summary>Chord (mm) of the line through <paramref name="o"/> along unit <paramref name="d"/> with the disc.</summary>
    public static double Chord(Vec3 o, Vec3 d, Disc disc)
    {
        double rx = disc.X - o.X, ry = disc.Y - o.Y;
        double along = rx * d.X + ry * d.Y, dist2 = rx * rx + ry * ry - along * along;
        double q = disc.RadiusMm * disc.RadiusMm - dist2;
        return q > 0.0 ? 2.0 * Math.Sqrt(q) : 0.0;
    }

    /// <summary>Fan-beam line integrals of the discs along every nominal ray of <paramref name="g"/> (one row at z = 0).</summary>
    public static Sinogram FanSinogram(FanBeamGeometry g, params Disc[] discs)
    {
        var s = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
        for (int v = 0; v < g.ViewsPerRotation; v++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(v, c, 0.0);
                double p = 0.0;
                foreach (Disc d in discs) p += d.MuPerMm * Chord(ray.Origin, ray.Direction, d);
                s.Values[s.Index(0, v, c)] = (float)p;
            }
        return s;
    }

    /// <summary>Parallel-beam line integral of the discs on the line x·(cos θ, sin θ) = s.</summary>
    public static double ParallelValue(double thetaRad, double sMm, params Disc[] discs)
    {
        double p = 0.0, c = Math.Cos(thetaRad), sn = Math.Sin(thetaRad);
        foreach (Disc d in discs)
        {
            double off = sMm - (d.X * c + d.Y * sn), q = d.RadiusMm * d.RadiusMm - off * off;
            if (q > 0.0) p += d.MuPerMm * 2.0 * Math.Sqrt(q);
        }
        return p;
    }

    /// <summary>Distance (mm) of the line (θ, s) to the nearest disc edge.</summary>
    public static double DistanceToEdges(double thetaRad, double sMm, params Disc[] discs) =>
        discs.Min(d => Math.Abs(Math.Abs(sMm - (d.X * Math.Cos(thetaRad) + d.Y * Math.Sin(thetaRad))) - d.RadiusMm));

    /// <summary>Mean of slice <paramref name="slice"/> in a disc ROI.</summary>
    public static double RoiMean(float[] image, ReconstructionGrid grid, double x, double y, double radiusMm, int slice = 0)
    {
        double sum = 0.0;
        int n = 0;
        int m = grid.Matrix;
        for (int row = 0; row < m; row++)
            for (int col = 0; col < m; col++)
            {
                double dx = grid.X(col) - x, dy = grid.Y(row) - y;
                if (dx * dx + dy * dy >= radiusMm * radiusMm) continue;
                sum += image[((long)slice * m + row) * m + col];
                n++;
            }
        Assert.True(n > 0, "empty ROI");
        return sum / n;
    }

    /// <summary>Synchronous progress sink.</summary>
    public sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
