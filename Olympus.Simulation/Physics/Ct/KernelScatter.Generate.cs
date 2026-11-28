using System.Globalization;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>What a scatter kernel table is generated for: the unit's gantry, the field (rows × row width), the coarse binning, the beam and the detector response.</summary>
public sealed record ScatterKernelSpec(FanBeamGeometry Geometry, int Rows, double RowWidthMm, Func<double, XraySpectrum> SpectrumAtFanAngle,
    ScatterResponse Response, string Identity)
{
    /// <summary>Detector channels per coarse bin.</summary>
    public int ChannelsPerBin { get; init; } = 8;

    /// <summary>Detector rows per coarse bin.</summary>
    public int RowsPerBin { get; init; } = 4;

    /// <summary>Water-equivalent thicknesses of the kernels, mm (0 = no scatter).</summary>
    public IReadOnlyList<double> WaterEquivalentThicknessMm { get; init; } = [0, 10, 25, 50, 100, 150, 200, 250, 300, 400];

    /// <summary>
    /// Monte Carlo histories per kernel (and per amplitude-calibration run): 7.5 × 10⁵, half the 1.5 × 10⁶ of Phase 5, so a cold
    /// acquisition that generates its tables fits the reference job's 6-minute budget; gated by the kernel SPR and correction physics
    /// tests (<c>CtScatterPhysicsTests</c>).
    /// </summary>
    public long HistoriesPerKernel { get; init; } = 750_000;

    /// <summary>Transport settings of the kernel runs (the thread count is the only one that does not change the table).</summary>
    public MonteCarloScatterOptions Transport { get; init; } = new() { HistoriesPerBatch = 4096, ForcedDetectionBins = 32 };

    /// <summary>Seed of the generation runs (fixed: a table belongs to the unit, beam and field, not to a study).</summary>
    public ulong GenerationSeed { get; init; } = 1;

    /// <summary>The anti-scatter grid of each coarse detector (e.g. <see cref="GridAcceptance.For"/>); none when null.</summary>
    public Func<ArcScatterDetector, ScatterAcceptance>? Acceptance { get; init; }

    /// <summary>Text of every parameter of <see cref="Acceptance"/> (part of the key; "none" without a grid).</summary>
    public string AcceptanceKey { get; init; } = "none";

    /// <summary>
    /// Water-equivalent length of the scanned object below the field centre along z, mm: the kernel and calibration water cylinders
    /// reach this far below the pencil (<see cref="KernelScatter.ObjectExtent"/>; the default is <see cref="KernelScatter.ScatterReachMm"/>).
    /// </summary>
    public double ObjectBelowMm { get; init; } = KernelScatter.ScatterReachMm;

    /// <summary>Water-equivalent length of the scanned object above the field centre along z, mm (see <see cref="ObjectBelowMm"/>).</summary>
    public double ObjectAboveMm { get; init; } = KernelScatter.ScatterReachMm;

    /// <summary>
    /// The cache key: identity, field, binning, kernel grid, histories, every transport setting that changes a table (forced-detection
    /// bins, batch size, cut-off, roulette), the generation seed, grid, object length and the physics data version.
    /// </summary>
    public string Key => string.Join(";", Identity, "grid=" + AcceptanceKey,
        FormattableString.Invariant($"object={ObjectBelowMm:R}/{ObjectAboveMm:R}"),
        FormattableString.Invariant($"sid={Geometry.SourceToIsocentreMm};sdd={Geometry.SourceToDetectorMm};ch={Geometry.Channels};pitch={Geometry.ChannelPitchRad:R};q={Geometry.QuarterDetectorOffset}"),
        FormattableString.Invariant($"rows={Rows}x{RowWidthMm:R};bins={ChannelsPerBin}x{RowsPerBin};wet={string.Join(",", WaterEquivalentThicknessMm.Select(w => w.ToString("R", CultureInfo.InvariantCulture)))};n={HistoriesPerKernel}"),
        FormattableString.Invariant($"fd={Transport.ForcedDetectionBins};batch={Transport.HistoriesPerBatch};cut={Transport.CutoffKeV:R};rr={Transport.RouletteWeightFraction:R}/{Transport.RouletteSurvival:R};seed={GenerationSeed}"),
        "physics=" + Pipeline.PhysicsDataVersion.Value, "sf=" + ScatteringFactorTables.Load().PayloadSha256, "kernel=" + KernelScatter.ModelVersion);
}

/// <summary>
/// Kernel scatter estimation (scatter kernel superposition): s(b) = Σ_b' B(b')·K_{w(b')}(b − b') / B(b), the scatter-to-blank ratio
/// of coarse bin b as the sum of the pencil kernels of every beamlet b', each taken at the beamlet's water-equivalent thickness w(b')
/// (from its primary projection value, beam hardening included) and weighted by the beamlet's blank signal B(b'), times an amplitude
/// factor fitted by Monte Carlo on water cylinders of 160, 240 and 320 mm and taken at each view's object size (<see cref="ScatterKernelTable.AmplitudeFor"/>; a thickness-difference
/// asymmetry factor exp(−κ·Δw) was tried and fitted worse). Kernels are
/// generated per unit, beam, field and object length by the Monte Carlo (<see cref="Generate"/>): a pencil beamlet through the axis of
/// a water cylinder of diameter w, so the lateral escape of scatter is that of a body section (slab kernels, laterally infinite, put
/// about 25 % too much scatter on the centre of a 200 mm cylinder and 30 % too little at the field edge); the kernel and calibration
/// cylinders extend along z as far as the scanned object does (<see cref="ObjectExtent"/>, binned to <see cref="LengthBinMm"/> and
/// clipped at <see cref="ScatterReachMm"/>; Phase 5: with fixed 300 mm cylinders the correction removed about 1.5 times the Monte
/// Carlo scatter of the 160 mm ACR phantom behind the grid); cached through an <see cref="IScatterKernelCache"/>.
/// Approximations: shift invariance along the arc and in z; the kernel spectrum is the beam at the bin's fan angle of the pencil
/// (the bowtie's hardening off axis is ignored).
/// </summary>
public static partial class KernelScatter
{
    /// <summary>Bump when the kernel model changes (invalidates cached tables).</summary>
    public const string ModelVersion = "k8-object-length-amplitude-by-size";

    /// <summary>
    /// Diameters of the water cylinders on which the amplitude is fitted, mm: the head and body CTDI sizes and one between (not the
    /// 200 mm check object); each as long along z as the table's object.
    /// </summary>
    public static IReadOnlyList<double> CalibrationDiametersMm { get; } = [160.0, 240.0, 320.0];

    /// <summary>Rays within this fraction of the calibration cylinder's radius enter the fit.</summary>
    private const double CalibrationRadiusFraction = 0.8;

    /// <summary>Largest voxel of the kernel cylinders, mm.</summary>
    private const double SlabVoxelMm = 2.5;

    /// <summary>Sub-samples per voxel axis for the cylinder's partial volume.</summary>
    private const int CylinderSubsamples = 4;

    /// <summary>Water thickness step and range of the per-channel water projection tables, mm.</summary>
    private const double WaterStepMm = 2.0, WaterMaxMm = 800.0;

    /// <summary>
    /// The geometry of the pencil beam's detector: <paramref name="geometry"/> with twice the channels (twice as wide as the field), the
    /// unit's pitch and detector aperture kept (the scatter detector's cell width; null, the pitch, for a unit without apertureMm).
    /// </summary>
    internal static FanBeamGeometry PencilGeometry(FanBeamGeometry geometry) => geometry.With(2 * geometry.Channels, geometry.ViewsPerRotation);

    /// <summary>The table for <paramref name="spec"/> from <paramref name="cache"/>, generated (and stored) when missing.</summary>
    public static ScatterKernelTable GetOrGenerate(ScatterKernelSpec spec, IScatterKernelCache cache, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(cache);
        string key = spec.Key;
        if (cache.TryGet(key) is { } cached) return cached;
        ScatterKernelTable table = Generate(spec, progress, cancellationToken);
        try
        {
            cache.Put(table);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a cache that cannot be written (read-only, locked) must not throw the generated table away
        }
        return table;
    }

    /// <summary>
    /// Generates the kernels of <paramref name="spec"/> by Monte Carlo (one pencil-beam run per water thickness, then one run per
    /// calibration diameter), seeded by <see cref="ScatterKernelSpec.GenerationSeed"/>; <paramref name="progress"/> gets 0–1 per run.
    /// </summary>
    public static ScatterKernelTable Generate(ScatterKernelSpec spec, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ulong seed = spec.GenerationSeed;
        int runs = spec.WaterEquivalentThicknessMm.Count + CalibrationDiametersMm.Count, done = 0;
        spec = spec with { Transport = spec.Transport with { RandomDomain = Rng.PhiloxDomain.KernelGeneration } };
        FanBeamGeometry g = spec.Geometry;
        var field = new ArcScatterDetector(g, 0, spec.Rows, spec.RowWidthMm, spec.ChannelsPerBin, spec.RowsPerBin);
        int n1 = field.Count1, n2 = field.Count2;
        ScatterSource full = field.Source(ScatterSpectrum.Uniform(spec.SpectrumAtFanAngle(0.0)));
        ScatterSpectrum spectrum = ScatterSpectrum.ByFanAngle(spec.SpectrumAtFanAngle, full.ApertureDistanceMm, full.HalfWidth1Mm, n1);
        TransportGrid empty = TransportGrid.FromFunction(new Vec3(-1, -1, -1), 1.0, 1, 1, 1, [BuiltInMaterials.Water], (_, _, _) => (-1, 0.0));
        double[] blank = new MonteCarloScatter(empty, field.Source(spectrum), field, spec.Response, acceptance: spec.Acceptance?.Invoke(field)).BlankSignal();
        // the pencil's detector is twice as wide and twice as tall as the field, so every offset |Δc| < n1, |Δr| < n2 is scored
        var det = new ArcScatterDetector(PencilGeometry(g), 0, 2 * spec.Rows, spec.RowWidthMm, spec.ChannelsPerBin, spec.RowsPerBin);
        ScatterAcceptance? pencilAcceptance = spec.Acceptance?.Invoke(det);
        int p1 = det.Count1, c0 = n1, r0 = n2, pencilBin = r0 * p1 + c0;
        // pencil beamlet aimed at the centre of bin (c0, r0)
        Vec3 target = det.Centre(pencilBin), axis = (target - det.SourceMm).Normalized();
        Vec3 axis1 = axis.Cross(new Vec3(0, 0, 1)).Normalized(), axis2 = axis1.Cross(axis);
        double sid = g.SourceToIsocentreMm, mag = g.SourceToDetectorMm / sid;
        double h1 = sid * Math.Tan(g.ChannelPitchRad * spec.ChannelsPerBin / 2.0), h2 = spec.RowWidthMm * spec.RowsPerBin / 2.0;
        double gammaPencil = det.BinGammaRad(c0);
        var pencil = new ScatterSource(det.SourceMm, axis, axis1, axis2, sid, h1, h2, ScatterSpectrum.Uniform(spec.SpectrumAtFanAngle(gammaPencil)));
        double r = (target - det.SourceMm).Length, cosDet = -axis.Dot(det.FaceNormal(target));
        double omegaBin = det.BinAreaMm2(pencilBin) * cosDet / (r * r), omegaPencil = pencil.ApertureAreaMm2 / (sid * sid);
        int batches = (int)Math.Max(2, spec.HistoriesPerKernel / spec.Transport.HistoriesPerBatch);
        int w1 = 2 * n1 - 1, w2 = 2 * n2 - 1;
        var kernels = new double[spec.WaterEquivalentThicknessMm.Count][];
        for (int k = 0; k < kernels.Length; k++)
        {
            double wet = spec.WaterEquivalentThicknessMm[k];
            kernels[k] = new double[w1 * w2];
            if (!(wet > 0))
            {
                progress?.Report((double)++done / runs);
                continue;
            }
            // a water cylinder of diameter = wet about the z axis (the pencil crosses it through the isocentre): its lateral escape
            // paths are those of a body cross-section, which a laterally infinite slab overestimates
            TransportGrid slab = WaterCylinder(wet, spec.ObjectBelowMm, spec.ObjectAboveMm);
            var mc = new MonteCarloScatter(slab, pencil, det, spec.Response, spec.Transport, pencilAcceptance);
            double beamletBlank = mc.BlankSignal()[pencilBin]; // blank at the pencil's bin (the aperture's size does not change it)
            double[] s = mc.Run(seed + (ulong)k, 0, batches, cancellationToken).MeanScatter();
            progress?.Report((double)++done / runs);
            var sum = new double[w1 * w2];
            var count = new int[w1 * w2];
            for (int b = 0; b < det.BinCount; b++)
            {
                int dc = b % p1 - c0, dr = b / p1 - r0;
                if (Math.Abs(dc) >= n1 || Math.Abs(dr) >= n2) continue;
                double v = s[b] / beamletBlank * (omegaBin / omegaPencil);
                foreach ((int a, int c) in new[] { (dc, dr), (-dc, dr), (dc, -dr), (-dc, -dr) }.Distinct())
                {
                    int idx = (c + n2 - 1) * w1 + a + n1 - 1;
                    sum[idx] += v;
                    count[idx]++;
                }
            }
            for (int i = 0; i < sum.Length; i++) kernels[k][i] = count[i] > 0 ? sum[i] / count[i] : 0.0;
        }
        var symmetric = new ScatterKernelTable(spec.Key, n1, n2, spec.ChannelsPerBin, spec.RowsPerBin, spec.WaterEquivalentThicknessMm.ToArray(), kernels,
            [WaterStepMm], WaterProjectionTables(spectrum, spec.Response, n1), blank, [CalibrationDiametersMm[^1]], [1.0]);
        var fits = CalibrationDiametersMm.Select((d, i) =>
        {
            var fit = CalibrateAmplitude(symmetric, spec, field, spectrum, seed + (ulong)i, d, cancellationToken);
            progress?.Report((double)++done / runs);
            return fit;
        }).ToArray();
        return new ScatterKernelTable(spec.Key, n1, n2, spec.ChannelsPerBin, spec.RowsPerBin, spec.WaterEquivalentThicknessMm.ToArray(), kernels,
            [WaterStepMm], WaterProjectionTables(spectrum, spec.Response, n1), blank, CalibrationDiametersMm.ToArray(), fits.Select(f => f.Amplitude).ToArray())
        { CalibrationRmsError = fits.Max(f => f.Rms) };
    }

    /// <summary>
    /// Fits the amplitude factor at one size: Monte Carlo scatter of a centred water cylinder of <paramref name="diameterMm"/> (the
    /// object's length along z, as the kernels) on the field's coarse detector; A = Σ e·m / Σ e² over the rays within 80 % of the radius (e the unscaled kernel estimate, m the
    /// Monte Carlo); returns A and the relative RMS error of A·e there.
    /// </summary>
    private static (double Amplitude, double Rms) CalibrateAmplitude(ScatterKernelTable table, ScatterKernelSpec spec, ArcScatterDetector field,
        ScatterSpectrum spectrum, ulong seed, double diameterMm, CancellationToken ct)
    {
        double radius = diameterMm / 2.0;
        TransportGrid cyl = WaterCylinder(diameterMm, spec.ObjectBelowMm, spec.ObjectAboveMm);
        var mc = new MonteCarloScatter(cyl, field.Source(spectrum), field, spec.Response, spec.Transport with { ForcedDetectionBins = 16 },
            spec.Acceptance?.Invoke(field));
        double[] blank = mc.BlankSignal(), primary = mc.AnalyticPrimary();
        int batches = (int)Math.Max(2, spec.HistoriesPerKernel / spec.Transport.HistoriesPerBatch);
        double[] s = ScatterSmoothing.Gaussian(mc.Run(seed + 1000, 0, batches, ct).MeanScatter().Select((v, b) => blank[b] > 0 ? v / blank[b] : 0).ToArray(),
            field.Count1, field.Count2, 1.0);
        double[] t = primary.Select((p, b) => blank[b] > 0 ? p / blank[b] : 1.0).ToArray();
        int[] inside = Enumerable.Range(0, field.BinCount)
            .Where(b => Math.Abs(spec.Geometry.SourceToIsocentreMm * Math.Sin(field.BinGammaRad(b % field.Count1))) <= CalibrationRadiusFraction * radius && s[b] > 0).ToArray();
        double[] est = EstimateView(table, t, 1.0);
        double amplitude = inside.Sum(b => est[b] * s[b]) / inside.Sum(b => est[b] * est[b]);
        double rms = Math.Sqrt(inside.Average(b => Math.Pow(amplitude * est[b] / s[b] - 1.0, 2)));
        return (amplitude, rms);
    }

    /// <summary>
    /// A water cylinder of <paramref name="diameterMm"/> about the z axis from z = −<paramref name="belowMm"/> to +<paramref name="aboveMm"/>
    /// (voxels of at most <see cref="SlabVoxelMm"/>; partial volume across the circle and at the two ends).
    /// </summary>
    private static TransportGrid WaterCylinder(double diameterMm, double belowMm, double aboveMm)
    {
        int nx = (int)Math.Ceiling(diameterMm / SlabVoxelMm);
        double h = diameterMm / nx, radius = diameterMm / 2.0;
        int below = (int)Math.Ceiling(belowMm / h), above = Math.Max(1, (int)Math.Ceiling(aboveMm / h));
        double z0 = -below * h, rho = BuiltInMaterials.Water.DensityGPerCm3.Value;
        return TransportGrid.FromFunction(new Vec3(-radius, -radius, z0), h, nx, nx, below + above, [BuiltInMaterials.Water], (i, j, k) =>
        {
            double lo = z0 + k * h, zFraction = Math.Max(0.0, Math.Min(lo + h, aboveMm) - Math.Max(lo, -belowMm)) / h;
            double f = InsideFraction(i, j, nx) * zFraction;
            return f > 0 ? (0, f * rho) : (-1, 0.0);
        });
    }

    /// <summary>Fraction of voxel column (i, j) of an n × n grid inside the inscribed circle (sub-sampled).</summary>
    private static double InsideFraction(int i, int j, int n)
    {
        int inside = 0;
        for (int a = 0; a < CylinderSubsamples; a++)
            for (int b = 0; b < CylinderSubsamples; b++)
            {
                double x = (i + (a + 0.5) / CylinderSubsamples) / n * 2 - 1, y = (j + (b + 0.5) / CylinderSubsamples) / n * 2 - 1;
                if (x * x + y * y <= 1.0) inside++;
            }
        return (double)inside / (CylinderSubsamples * CylinderSubsamples);
    }

    /// <summary>Per coarse channel bin, −ln(Σ φR e^(−μ_w(E)·w) / Σ φR) at w = 0, step, … (mm).</summary>
    private static double[][] WaterProjectionTables(ScatterSpectrum spectrum, ScatterResponse response, int bins1)
    {
        int nw = (int)(WaterMaxMm / WaterStepMm) + 1;
        var result = new double[bins1][];
        for (int c = 0; c < bins1; c++)
        {
            int sb = Math.Min(c * spectrum.Bins / bins1, spectrum.Bins - 1);
            ReadOnlySpan<double> e = spectrum.Energies(sb), p = spectrum.Probabilities(sb);
            double[] weight = new double[e.Length], muPerMm = new double[e.Length];
            double norm = 0.0;
            for (int i = 0; i < e.Length; i++)
            {
                weight[i] = p[i] * response(e[i]);
                norm += weight[i];
                muPerMm[i] = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, e[i]) * TransportGrid.CmPerMm;
            }
            result[c] = new double[nw];
            for (int k = 1; k < nw; k++)
            {
                double sum = 0.0;
                for (int i = 0; i < e.Length; i++) sum += weight[i] * Math.Exp(-muPerMm[i] * k * WaterStepMm);
                result[c][k] = -Math.Log(sum / norm);
            }
        }
        return result;
    }
}
