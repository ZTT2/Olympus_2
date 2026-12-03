using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// The expected primary (unscattered) signal of a radiograph per mAs, per pixel: the energy left in the receptor, Σ_E N(E)·T(E)·R(E),
/// and its second moment Σ_E N(E)·T(E)·R(E)², which gives the quantum noise variance (divided by the Swank factor). N is the photons
/// reaching the pixel (inverse square from the 1 m fluence, the pixel area and the obliquity of the panel), T the transmission through
/// the phantom and the air on the way (exact chords, <see cref="RadiographTracer"/>), R the receptor response (<see cref="CsiReceptor"/>).
/// </summary>
/// <param name="Columns">Pixels per row.</param>
/// <param name="Rows">Rows.</param>
/// <param name="EnergyKeVPerMas">Mean energy left per pixel per mAs, keV.</param>
/// <param name="EnergySquaredPerMas">Σ N·T·R² per pixel per mAs, keV² (the Poisson variance of the energy signal before the Swank factor).</param>
public sealed record PrimarySignal(int Columns, int Rows, float[] EnergyKeVPerMas, float[] EnergySquaredPerMas);

/// <summary>Computes a <see cref="PrimarySignal"/>.</summary>
public static class PrimaryImage
{
    /// <summary>
    /// The primary signal of <paramref name="geometry"/> through the phantom of <paramref name="tracer"/>, for the beam
    /// <paramref name="perMasAt1m"/> (photons per mm² per bin per mAs at 1 m, <see cref="TubeBeam.PerMasAt1m"/>); energies are grouped
    /// into bins of <paramref name="groupKeV"/> (fluence-weighted mean energy each). <paramref name="transmissionAt"/> (optional) is an
    /// extra per-pixel, per-energy transmission, e.g. an anti-scatter grid's primary transmission.
    /// </summary>
    public static PrimarySignal Compute(IRadiographTracer tracer, PhantomMaterialLibrary materials, ProjectionGeometry geometry, XraySpectrum perMasAt1m,
        CsiReceptor receptor, double groupKeV = 2.0, Func<int, double, double>? transmissionAt = null, int maxDegreeOfParallelism = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tracer);
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(perMasAt1m);
        ArgumentNullException.ThrowIfNull(receptor);
        if (!(groupKeV >= 1.0)) throw new ArgumentOutOfRangeException(nameof(groupKeV), groupKeV, "Groups are at least 1 keV wide.");

        (double[] e, double[] n) = Group(perMasAt1m, groupKeV);
        int groups = e.Length;
        double[] r = e.Select(receptor.AbsorbedKeV).ToArray();
        double[][] mu = tracer.MaterialKeys.Select(k => MuPerMm(materials.Resolve(k), e)).ToArray();
        double[] muWorld = MuPerMm(materials.Resolve(tracer.WorldMaterialKey), e);
        Vec3 normal = geometry.Normal;
        double pixelArea = geometry.PitchMm * geometry.PitchMm;
        const double OneMetreSq = 1000.0 * 1000.0;

        var s1 = new float[geometry.PixelCount];
        var s2 = new float[geometry.PixelCount];
        var active = new ThreadLocal<int[]>(() => new int[mu.Length]);
        tracer.TraceAll(geometry, (pixel, pathMm, coveredMm, _, weighted) =>
        {
            int[] act = active.Value!;
            int na = 0;
            for (int m = 0; m < weighted.Length; m++) if (weighted[m] > 0.0) act[na++] = m;
            Vec3 to = geometry.PixelCentre(pixel % geometry.Columns, pixel / geometry.Columns);
            double cos = (to - geometry.Source).Dot(normal) / pathMm;
            double photonsScale = OneMetreSq / (pathMm * pathMm) * pixelArea * cos;
            double airMm = pathMm - coveredMm;
            double a = 0.0, b = 0.0;
            for (int g = 0; g < groups; g++)
            {
                double li = muWorld[g] * airMm;
                for (int k = 0; k < na; k++) li += mu[act[k]][g] * weighted[act[k]];
                double t = Math.Exp(-li);
                if (transmissionAt is not null) t *= transmissionAt(pixel, e[g]);
                double nt = n[g] * t;
                a += nt * r[g];
                b += nt * r[g] * r[g];
            }
            s1[pixel] = (float)(a * photonsScale);
            s2[pixel] = (float)(b * photonsScale);
        }, maxDegreeOfParallelism, cancellationToken);
        return new PrimarySignal(geometry.Columns, geometry.Rows, s1, s2);
    }

    /// <summary>Groups the 1 keV bins into bins of <paramref name="width"/> keV: fluence sum and fluence-weighted mean energy, empty groups dropped.</summary>
    internal static (double[] Energies, double[] Fluence) Group(XraySpectrum s, double width)
    {
        var energies = new List<double>();
        var fluence = new List<double>();
        double lo = 0.0;
        double sumN = 0.0, sumNE = 0.0;
        for (int i = 0; i < s.EnergiesKeV.Count; i++)
        {
            double en = s.EnergiesKeV[i], phi = s.Fluence[i];
            if (en >= lo + width && sumN > 0) { energies.Add(sumNE / sumN); fluence.Add(sumN); sumN = sumNE = 0; }
            while (en >= lo + width) lo += width;
            if (phi > 0) { sumN += phi; sumNE += phi * en; }
        }
        if (sumN > 0) { energies.Add(sumNE / sumN); fluence.Add(sumN); }
        return (energies.ToArray(), fluence.ToArray());
    }

    private static double[] MuPerMm(PhantomMaterial m, double[] energies) =>
        energies.Select(e => MaterialMixing.LinearAttenuationPerCm(m, e) / 10.0).ToArray();
}
