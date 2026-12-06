using System.Diagnostics;
using System.Numerics;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Pipeline;

/// <summary>An MR study to simulate: the head model and the series to acquire.</summary>
public sealed record MrStudyRequest(MrHeadModel Model, IReadOnlyList<MrSeries> Series)
{
    /// <summary>
    /// Tissue overrides by model tissue key (decision D23). A model key may carry a suffix after '#' (<c>brain-grey#infarct</c>)
    /// so that a lesion is its own fraction map; the part before '#' names the library tissue it starts from.
    /// </summary>
    public IReadOnlyDictionary<string, TissueOverride> Overrides { get; init; } = new Dictionary<string, TissueOverride>();

    /// <summary>Noise seed.</summary>
    public int Seed { get; init; } = 1;

    /// <summary>Whether thermal noise is added.</summary>
    public bool Noise { get; init; } = true;

    /// <summary>Tilt of the axial slices about the left–right axis in degrees (corpus-callosum angulation, decision D22).</summary>
    public double PitchDeg { get; init; }

    /// <summary>Centre of the slice stack in LPS mm; null for the centroid of the brain (grey and white matter).</summary>
    public (double X, double Y, double Z)? CentreMm { get; init; }

    /// <summary>
    /// The slices' row direction (along a row, the way the columns count) and column direction (down a column) as LPS unit vectors, for a
    /// prescribed slice group (D253); null for axial slices tilted by <see cref="PitchDeg"/>. The slices stack along row × column. The phase
    /// axis <see cref="PhaseEncodeAxis.LeftRight"/> then means along the row direction, <see cref="PhaseEncodeAxis.AnteriorPosterior"/> down
    /// the columns.
    /// </summary>
    public ((double X, double Y, double Z) Row, (double X, double Y, double Z) Column)? Orientation { get; init; }

    /// <summary>
    /// How the patient lies in the scanner (D257, <see cref="ScannerPose"/>); head-first supine by default. <see cref="CentreMm"/>,
    /// <see cref="Orientation"/> and the default axial directions are in the scanner frame (the LPS frame of a head-first supine patient);
    /// the model stays in patient LPS and is sampled through <see cref="ScannerPose.ToPatient"/>. Every pose keeps the body's long axis on
    /// B0, so the field map is the patient's own. The result and its images are in patient LPS, as DICOM wants.
    /// </summary>
    public ScannerPatientPosition Pose { get; init; } = ScannerPatientPosition.Hfs;

    /// <summary>
    /// Voxel edge of the susceptibility field map, mm (about 1 mm for a head; a body needs a coarser one, D253: the padded Fourier grid of a
    /// trunk at 1 mm does not fit in memory).
    /// </summary>
    public double FieldMapMm { get; init; } = 1.0;

    /// <summary>
    /// Whether flowing blood washes out of spin echoes (D266, <see cref="MrFlow"/>): the model's plain arterial and venous blood lose the
    /// share that leaves the slice before the refocusing pulse. Off by default (the head studies' validated images stay as they were).
    /// </summary>
    public bool FlowVoids { get; init; }

    /// <summary>
    /// The patient's breathing during the non-diffusion series (D267, <see cref="MrBreathing"/>), or null for breath-held and triggered
    /// series (no motion).
    /// </summary>
    public MrBreathing? Breathing { get; init; }

    /// <summary>Parallelism cap (−1 for all cores).</summary>
    public int MaxDop { get; init; } = -1;

    /// <summary>Called with a short note after each stage (progress and timing).</summary>
    public Action<string>? StepDone { get; init; }
}

/// <summary>
/// One reconstructed axial image: <see cref="Rows"/> run anterior → posterior, <see cref="Columns"/> patient right → left
/// (radiological view from the feet). <see cref="CentreMm"/> is the LPS centre of the slice.
/// </summary>
public sealed record MrImage(int Rows, int Columns, double RowSpacingMm, double ColumnSpacingMm, float[] Pixels, (double X, double Y, double Z) CentreMm);

/// <summary>One output series: magnitude images per slice (or a derived map).</summary>
public sealed record MrSeriesResult(MrSeries Series, string Description, IReadOnlyList<MrImage> Images, double? BValue, bool IsDerived, double NoiseSigma);

/// <summary>The simulated study.</summary>
public sealed record MrStudyResult(IReadOnlyList<MrSeriesResult> Series, double Seconds, double PitchDeg, (double X, double Y, double Z) CentreMm, (double X, double Y, double Z) SliceNormal)
{
    /// <summary>The slices' row direction (LPS unit vector, D253); null: (1, 0, 0), the axial row of <see cref="PitchDeg"/>.</summary>
    public (double X, double Y, double Z)? RowDirection { get; init; }

    /// <summary>The slices' column direction (LPS unit vector, D253); null: the axial column tilted by <see cref="PitchDeg"/>.</summary>
    public (double X, double Y, double Z)? ColumnDirection { get; init; }

    /// <summary>How the patient lay (D257); the directions, centres and normal above are in the patient's LPS.</summary>
    public ScannerPatientPosition Pose { get; init; } = ScannerPatientPosition.Hfs;
}

/// <summary>
/// Simulates an axial MR study on a <see cref="MrHeadModel"/>. Per slice, the tissue fractions are averaged through a
/// rectangular slice profile; each series' water and fat signals come from <see cref="MrSignal"/> per tissue, are weighted by the
/// fractions, and go through <see cref="MrAcquisition"/> with the series' line timing, the signal-weighted relaxation rate and the
/// off-resonance of the susceptibility field map (EPI and gradient echoes). Fat is suppressed to
/// <see cref="MrProtocols.FatSuppressionResidue"/> where the series asks for it and is shifted by its chemical shift (main peak,
/// −3.4 ppm, Hamilton et al. 2011 via the tissue library) in EPI and gradient echoes. Noise follows
/// <see cref="MrProtocols.ReferenceWhiteMatterSnr"/> scaled by voxel volume, √(samples × averages) and B0. Not modelled: slice
/// cross-talk, B1 inhomogeneity, coil shading (D20, off by default), flow, motion, Gibbs filtering, multi-peak fat, the
/// reversible T2′ symmetry of spin-echo EPI (blur uses T2*), readout chemical shift in spin-echo series.
/// </summary>
public static class MrStudyPipeline
{
    private const double AirSusceptibilityPpm = 0.36;
    private const double FatShiftPpm = -3.4;

    /// <summary>Runs the study.</summary>
    public static MrStudyResult Run(MrStudyRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Series.Count == 0) throw new ArgumentException("The study needs at least one series.", nameof(request));
        var clock = Stopwatch.StartNew();
        MrHeadModel model = request.Model;
        var options = new ParallelOptions { MaxDegreeOfParallelism = request.MaxDop, CancellationToken = cancellationToken };
        int tissueCount = model.TissueKeys.Count;

        // Tissue parameters per field strength.
        var tissuesByField = new Dictionary<double, MrTissue[]>();
        foreach (double field in request.Series.Select(s => s.FieldTesla).Distinct())
            tissuesByField[field] = model.TissueKeys.Select(key => Resolve(key, field, request.Overrides)).ToArray();

        // D257: the slice group is prescribed in the scanner frame; everything below runs in the patient's LPS.
        Transform3 toPatient = ScannerPose.ToPatient(request.Pose);
        (double X, double Y, double Z) ToPatient((double X, double Y, double Z) v)
        {
            Vec3 p = toPatient.TransformVector(new Vec3(v.X, v.Y, v.Z));
            return (p.X, p.Y, p.Z);
        }
        (double X, double Y, double Z) centre = request.CentreMm is { } given ? ToPatient(given) : BrainCentroid(model);
        double pitch = request.PitchDeg * Math.PI / 180;
        var ex = (X: 1.0, Y: 0.0, Z: 0.0);
        var ey = (X: 0.0, Y: Math.Cos(pitch), Z: -Math.Sin(pitch));
        var normal = (X: 0.0, Y: Math.Sin(pitch), Z: Math.Cos(pitch));
        if (request.Orientation is { } orientation)
        {
            var (row, column) = orientation;
            ex = Unit(row);
            double along = ex.X * column.X + ex.Y * column.Y + ex.Z * column.Z; // keep the column square to the row
            ey = Unit((column.X - along * ex.X, column.Y - along * ex.Y, column.Z - along * ex.Z));
            normal = (ex.Y * ey.Z - ex.Z * ey.Y, ex.Z * ey.X - ex.X * ey.Z, ex.X * ey.Y - ex.Y * ey.X);
        }
        bool posed = request.Pose != ScannerPatientPosition.Hfs;
        if (posed)
        {
            ex = ToPatient(ex);
            ey = ToPatient(ey);
            normal = ToPatient(normal);
        }

        // Susceptibility field map (ppm), on a grid of about 1 mm.
        Func<double, double, double, double>? fieldPpmAt = null;
        if (request.Series.Any(s => s.Kind is MrSequenceKind.DiffusionEpi or MrSequenceKind.GradientEcho or MrSequenceKind.SusceptibilityWeighted))
        {
            fieldPpmAt = FieldMap(model, tissuesByField.Values.First(), request.FieldMapMm, options);
            request.StepDone?.Invoke($"field map {clock.Elapsed.TotalSeconds:F1} s");
        }

        // The in-plane sampling grid: model spacing, wide enough for every series' FOV.
        double d = model.SpacingMm;
        int nu = Even(request.Series.Max(s => (s.PhaseAxis == PhaseEncodeAxis.LeftRight ? s.PhaseFovMm : s.ReadoutFovMm) / d));
        int nv = Even(request.Series.Max(s => (s.PhaseAxis == PhaseEncodeAxis.LeftRight ? s.ReadoutFovMm : s.PhaseFovMm) / d));

        var outputs = request.Series.Select(_ => new List<(int Slice, Complex[][] Images, double Sigma, MrImage Meta)>()).ToArray();
        foreach (var group in request.Series.Select((s, i) => (s, i)).GroupBy(g => (g.s.Slices, g.s.SliceThicknessMm, g.s.SliceGapMm)))
        {
            var (slices, thickness, gap) = group.Key;
            for (int slice = 0; slice < slices; slice++)
            {
                double w = (slice - (slices - 1) / 2.0) * (thickness + gap);
                var sliceCentre = (X: centre.X + w * normal.X, Y: centre.Y + w * normal.Y, Z: centre.Z + w * normal.Z);
                float[][] fractions = SampleSlice(model, sliceCentre, ex, ey, normal, nu, nv, thickness, options);
                float[] fieldPpm = fieldPpmAt is null ? [] : SampleField(fieldPpmAt, sliceCentre, ex, ey, nu, nv, d, options);
                foreach (var (series, index) in group)
                {
                    double[] keep = model.TissueKeys.Select(k => request.FlowVoids && MrFlow.VelocityOf(k) is double v
                        ? MrFlow.Remaining(MrFlow.IsSpinEcho(series.Kind), series.TeMs, series.SliceThicknessMm, v, normal.Z) : 1.0).ToArray();
                    Complex[][] images = Acquire(series, tissuesByField[series.FieldTesla], keep, fractions, fieldPpm, nu, nv, d, options,
                        request.Breathing, ex, ey, HashCode.Combine(request.Seed, index, slice));
                    double sigma = request.Noise ? NoiseSigma(series, tissuesByField) : 0;
                    for (int b = 0; b < images.Length; b++)
                        MrNoise.AddComplexGaussian(images[b], series.ReadoutMatrix, sigma,
                            HashCode.Combine(request.Seed, index, slice, b));
                    outputs[index].Add((slice, images, sigma, Meta(series, sliceCentre)));
                }
            }
            request.StepDone?.Invoke($"{slices} slices of {string.Join(", ", group.Select(g => g.s.Name))} {clock.Elapsed.TotalSeconds:F1} s");
        }

        var results = new List<MrSeriesResult>();
        for (int i = 0; i < request.Series.Count; i++)
            results.AddRange(Finish(request.Series[i], outputs[i].OrderBy(o => o.Slice).ToList()));
        return new MrStudyResult(results, clock.Elapsed.TotalSeconds, request.PitchDeg, centre, normal)
        {
            RowDirection = request.Orientation is null && !posed ? null : ex,
            ColumnDirection = request.Orientation is null && !posed ? null : ey,
            Pose = request.Pose,
        };
    }

    private static (double X, double Y, double Z) Unit((double X, double Y, double Z) v)
    {
        double length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        if (!(length > 0)) throw new ArgumentException("A slice direction must not be zero.");
        return (v.X / length, v.Y / length, v.Z / length);
    }

    private static MrTissue Resolve(string modelKey, double field, IReadOnlyDictionary<string, TissueOverride> overrides)
    {
        string baseKey = modelKey.Split('#')[0];
        MrTissue tissue = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(baseKey), field);
        return overrides.TryGetValue(modelKey, out TissueOverride? o) ? tissue.With(o with { TissueKey = baseKey }) : tissue;
    }

    private static bool IsBrain(string key) => key.StartsWith("brain-grey", StringComparison.Ordinal) || key.StartsWith("brain-white", StringComparison.Ordinal);

    /// <summary>
    /// The fraction-weighted centroid of grey and white matter (lesion maps of them included) in LPS mm: where the slice stack is
    /// centred unless the request says otherwise; the grid's centre when the model has no brain.
    /// </summary>
    public static (double X, double Y, double Z) BrainCentroid(MrHeadModel model)
    {
        double sx = 0, sy = 0, sz = 0, total = 0;
        for (int t = 0; t < model.TissueKeys.Count; t++)
        {
            if (!IsBrain(model.TissueKeys[t])) continue;
            ReadOnlySpan<byte> f = model.Fractions(t);
            for (int z = 0; z < model.Nz; z++)
                for (int y = 0; y < model.Ny; y++)
                    for (int x = 0; x < model.Nx; x++)
                    {
                        byte v = f[(int)model.Index(x, y, z)];
                        if (v == 0) continue;
                        sx += v * x; sy += v * y; sz += v * z; total += v;
                    }
        }
        if (total == 0) return (model.OriginMm.X + (model.Nx - 1) * model.SpacingMm / 2, model.OriginMm.Y + (model.Ny - 1) * model.SpacingMm / 2, model.OriginMm.Z + (model.Nz - 1) * model.SpacingMm / 2);
        return (model.OriginMm.X + sx / total * model.SpacingMm, model.OriginMm.Y + sy / total * model.SpacingMm, model.OriginMm.Z + sz / total * model.SpacingMm);
    }

    private static Func<double, double, double, double> FieldMap(MrHeadModel model, MrTissue[] tissues, double fieldMapMm, ParallelOptions options)
    {
        int factor = Math.Max(1, (int)Math.Round(fieldMapMm / model.SpacingMm));
        bool hasBrain = model.TissueKeys.Any(IsBrain);
        MrHeadModel coarse = model.Downsampled(factor);
        int n = coarse.Nx * coarse.Ny * coarse.Nz;
        var chi = new float[n];
        var mask = new bool[n];
        Parallel.For(0, n, options, v =>
        {
            double sum = 0, chiSum = 0, brain = 0;
            for (int t = 0; t < tissues.Length; t++)
            {
                double f = coarse.Fractions(t)[v] / 255.0;
                sum += f;
                chiSum += f * tissues[t].SusceptibilityPpm;
                if (IsBrain(coarse.TissueKeys[t])) brain += f;
            }
            chi[v] = (float)(chiSum + Math.Max(0, 1 - sum) * AirSusceptibilityPpm);
            mask[v] = hasBrain ? brain > 0.5 : sum > 0.5; // the frequency is set on the brain in a head, on the body otherwise (D253)
        });
        float[] ppm = SusceptibilityField.RelativeFieldPpm(chi, coarse.Nx, coarse.Ny, coarse.Nz, coarse.SpacingMm, coarse.SpacingMm, coarse.SpacingMm,
            AirSusceptibilityPpm, margin: 16, maxDop: options.MaxDegreeOfParallelism, cancellationToken: options.CancellationToken);
        SusceptibilityField.RemoveMean(ppm, mask);
        return (x, y, z) =>
        {
            double gx = (x - coarse.OriginMm.X) / coarse.SpacingMm, gy = (y - coarse.OriginMm.Y) / coarse.SpacingMm, gz = (z - coarse.OriginMm.Z) / coarse.SpacingMm;
            int x0 = (int)Math.Floor(gx), y0 = (int)Math.Floor(gy), z0 = (int)Math.Floor(gz);
            double value = 0;
            for (int dz = 0; dz < 2; dz++)
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int xi = Math.Clamp(x0 + dx, 0, coarse.Nx - 1), yi = Math.Clamp(y0 + dy, 0, coarse.Ny - 1), zi = Math.Clamp(z0 + dz, 0, coarse.Nz - 1);
                        double weight = (dx == 0 ? 1 - (gx - x0) : gx - x0) * (dy == 0 ? 1 - (gy - y0) : gy - y0) * (dz == 0 ? 1 - (gz - z0) : gz - z0);
                        value += weight * ppm[coarse.Index(xi, yi, zi)];
                    }
            return value;
        };
    }

    private static float[][] SampleSlice(MrHeadModel model, (double X, double Y, double Z) c, (double X, double Y, double Z) ex,
        (double X, double Y, double Z) ey, (double X, double Y, double Z) normal, int nu, int nv, double thickness, ParallelOptions options)
    {
        int tissues = model.TissueKeys.Count;
        var maps = new float[tissues][];
        for (int t = 0; t < tissues; t++) maps[t] = new float[nu * nv];
        double d = model.SpacingMm;
        int samples = Math.Max(1, (int)Math.Ceiling(thickness / (d / 2)));
        Parallel.For(0, nv, options, () => new double[tissues], (iv, _, sums) =>
        {
            double v = (iv - nv / 2) * d;
            for (int iu = 0; iu < nu; iu++)
            {
                double u = (iu - nu / 2) * d;
                Array.Clear(sums);
                for (int k = 0; k < samples; k++)
                {
                    double t = ((k + 0.5) / samples - 0.5) * thickness;
                    model.AccumulateFractions(
                        c.X + u * ex.X + v * ey.X + t * normal.X,
                        c.Y + u * ex.Y + v * ey.Y + t * normal.Y,
                        c.Z + u * ex.Z + v * ey.Z + t * normal.Z, 1.0 / samples, sums);
                }
                for (int t = 0; t < tissues; t++) maps[t][iv * nu + iu] = (float)sums[t];
            }
            return sums;
        }, _ => { });
        return maps;
    }

    private static float[] SampleField(Func<double, double, double, double> fieldPpmAt, (double X, double Y, double Z) c,
        (double X, double Y, double Z) ex, (double X, double Y, double Z) ey, int nu, int nv, double d, ParallelOptions options)
    {
        var field = new float[nu * nv];
        Parallel.For(0, nv, options, iv =>
        {
            double v = (iv - nv / 2) * d;
            for (int iu = 0; iu < nu; iu++)
            {
                double u = (iu - nu / 2) * d;
                field[iv * nu + iu] = (float)fieldPpmAt(c.X + u * ex.X + v * ey.X, c.Y + u * ex.Y + v * ey.Y, c.Z + u * ex.Z + v * ey.Z);
            }
        });
        return field;
    }

    /// <summary>Signal of each tissue for the series (before any b-value weighting), and its relaxation rate for blur.</summary>
    private static (double Signal, double RatePerMs) TissueSignal(MrSeries s, MrTissue t) => s.Kind switch
    {
        MrSequenceKind.SpinEcho => (MrSignal.SpinEcho(t, s.TrMs, s.TeMs), Rate(t.T2Ms)),
        MrSequenceKind.TurboSpinEcho => (MrSignal.TurboSpinEcho(t, s.TrMs, s.TeMs, s.EchoTrainLength, s.EchoSpacingMs), Rate(t.T2Ms)),
        MrSequenceKind.InversionRecoveryTse => (MrSignal.InversionRecovery(t, s.TrMs, s.TiMs, s.TeMs, s.EchoTrainLength, s.EchoSpacingMs), Rate(t.T2Ms)),
        MrSequenceKind.GradientEcho or MrSequenceKind.SusceptibilityWeighted => (MrSignal.SpoiledGradientEcho(t, s.TrMs, s.TeMs, s.FlipDeg), Rate(t.T2StarMs)),
        MrSequenceKind.DiffusionEpi => (MrSignal.SpinEcho(t, s.TrMs, s.TeMs), Rate(t.T2StarMs)),
        _ => throw new NotSupportedException(s.Kind.ToString()),
    };

    private static double Rate(double timeMs) => timeMs > 0 ? 1 / timeMs : 0;

    private static Complex[][] Acquire(MrSeries s, MrTissue[] tissues, double[] keep, float[][] fractions, float[] fieldPpm, int nu, int nv, double d, ParallelOptions options,
        MrBreathing? breathing = null, (double X, double Y, double Z) ex = default, (double X, double Y, double Z) ey = default, int seed = 0)
    {
        int n = nu * nv;
        bool phaseLr = s.PhaseAxis == PhaseEncodeAxis.LeftRight;
        // MrAcquisition phase-encodes along its rows (y); for left–right phase encoding the sampled slice is transposed.
        int ax = phaseLr ? nv : nu, ay = phaseLr ? nu : nv;
        int roMatrix = s.ReadoutMatrix, peMatrix = s.PhaseMatrix;
        double hzPerPpm = SusceptibilityField.OffResonanceHz(1, s.FieldTesla);
        bool epi = s.Kind == MrSequenceKind.DiffusionEpi;
        bool offResonance = fieldPpm.Length != 0 && s.Kind is MrSequenceKind.DiffusionEpi or MrSequenceKind.GradientEcho or MrSequenceKind.SusceptibilityWeighted;
        double fatKeep = s.FatSuppression ? MrProtocols.FatSuppressionResidue : 1;
        double[] times = epi
            ? MrAcquisition.EpiLineTimes(peMatrix, s.TeMs, s.EchoSpacingMs, s.Acceleration)
            : s.Kind is MrSequenceKind.TurboSpinEcho or MrSequenceKind.InversionRecoveryTse
                ? MrAcquisition.TurboSpinEchoLineTimes(peMatrix, s.EchoTrainLength, s.EchoSpacingMs, s.TeMs)
                : MrAcquisition.SingleEchoLineTimes(peMatrix, s.TeMs);
        double phaseReference = s.Kind is MrSequenceKind.GradientEcho or MrSequenceKind.SusceptibilityWeighted ? 0 : s.TeMs;
        IReadOnlyList<double> bValues = epi ? s.BValues : [0];
        // D267: breathing moves the body along the phase-encode axis line by line (not single-shot EPI: one shot per slice)
        float[] motion = [];
        double[] shifts = [];
        if (breathing is not null && !epi)
        {
            var pe = phaseLr ? ex : ey;
            double along = Math.Abs(pe.Y); // the body moves front to back; only that share lies on the phase-encode axis
            double[]? lineSeconds = MrBreathing.LineSeconds(s, peMatrix);
            if (lineSeconds is not null && along > 0)
            {
                motion = breathing.Weights(fractions, nu, nv, phaseLr, ax, ex, ey, d);
                double phase = new Random(seed).NextDouble() * 2 * Math.PI;
                shifts = lineSeconds.Select(t => along * breathing.ShiftMm(t, phase)).ToArray();
            }
        }
        var signal = tissues.Select((t, i) => { var x = TissueSignal(s, t); return (Signal: x.Signal * keep[i], x.RatePerMs); }).ToArray(); // D266: washed-out blood

        var images = new Complex[bValues.Count][];
        for (int b = 0; b < bValues.Count; b++)
        {
            var water = new Complex[n];
            var fat = new Complex[n];
            var rate = new float[n];
            var offRes = offResonance ? new float[n] : [];
            var fatOffRes = offResonance ? new float[n] : [];
            double bValue = bValues[b];
            bool separateFat = offResonance;
            Parallel.For(0, nv, options, iv =>
            {
                for (int iu = 0; iu < nu; iu++)
                {
                    int src = iv * nu + iu;
                    int dst = phaseLr ? iu * ax + iv : src;
                    double w = 0, f = 0, rateSum = 0;
                    for (int t = 0; t < tissues.Length; t++)
                    {
                        double fraction = fractions[t][src];
                        if (fraction <= 0) continue;
                        double sig = signal[t].Signal * fraction * Math.Exp(-bValue * tissues[t].AdcMm2PerS);
                        double ff = tissues[t].FatFraction;
                        double water = sig * (1 - ff), fatPart = sig * ff * fatKeep;
                        w += water;
                        f += fatPart;
                        rateSum += (water + fatPart) * signal[t].RatePerMs;
                    }
                    double total = w + f;
                    rate[dst] = total > 0 ? (float)(rateSum / total) : 0;
                    if (separateFat)
                    {
                        water[dst] = w;
                        fat[dst] = f;
                        offRes[dst] = (float)(fieldPpm[src] * hzPerPpm);
                        fatOffRes[dst] = (float)((fieldPpm[src] + FatShiftPpm) * hzPerPpm);
                    }
                    else water[dst] = w + f;
                }
            });
            double fovX = s.ReadoutFovMm, fovY = s.PhaseFovMm;
            Complex[] image = MrAcquisition.Acquire(water, rate, offRes, ax, ay, d, d, roMatrix, peMatrix, fovX, fovY, times, s.TeMs, phaseReference,
                options.MaxDegreeOfParallelism, options.CancellationToken, motion, shifts);
            if (separateFat && fat.Any(c => c != Complex.Zero))
            {
                Complex[] fatImage = MrAcquisition.Acquire(fat, rate, fatOffRes, ax, ay, d, d, roMatrix, peMatrix, fovX, fovY, times, s.TeMs, phaseReference,
                    options.MaxDegreeOfParallelism, options.CancellationToken, motion, shifts);
                for (int i = 0; i < image.Length; i++) image[i] += fatImage[i];
            }
            images[b] = image;
        }
        return images;
    }

    private static double NoiseSigma(MrSeries s, Dictionary<double, MrTissue[]> tissuesByField)
    {
        // Reference: the 1.5 T protocol's DWI b = 0, where white matter has MrProtocols.ReferenceWhiteMatterSnr.
        MrSeries reference = MrProtocols.Stroke1p5T.Series[0];
        MrTissue white = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("brain-white"), reference.FieldTesla);
        double sigmaReference = MrSignal.SpinEcho(white, reference.TrMs, reference.TeMs) / MrProtocols.ReferenceWhiteMatterSnr;
        double volumeRatio = Voxel(reference) / Voxel(s);
        double samplesRatio = Samples(reference) / Samples(s);
        return sigmaReference * volumeRatio * Math.Sqrt(samplesRatio) * (reference.FieldTesla / s.FieldTesla);
    }

    private static double Voxel(MrSeries s) => s.ReadoutFovMm / s.ReadoutMatrix * (s.PhaseFovMm / s.PhaseMatrix) * s.SliceThicknessMm;

    private static double Samples(MrSeries s) => (double)s.ReadoutMatrix * s.PhaseMatrix / s.Acceleration * s.Averages * (s.ThreeDimensional ? s.Slices : 1);

    private static MrImage Meta(MrSeries s, (double X, double Y, double Z) centre)
    {
        bool phaseLr = s.PhaseAxis == PhaseEncodeAxis.LeftRight;
        int columns = phaseLr ? s.PhaseMatrix : s.ReadoutMatrix;
        int rows = phaseLr ? s.ReadoutMatrix : s.PhaseMatrix;
        double columnSpacing = (phaseLr ? s.PhaseFovMm : s.ReadoutFovMm) / columns;
        double rowSpacing = (phaseLr ? s.ReadoutFovMm : s.PhaseFovMm) / rows;
        return new MrImage(rows, columns, rowSpacing, columnSpacing, [], centre);
    }

    private static IEnumerable<MrSeriesResult> Finish(MrSeries s, List<(int Slice, Complex[][] Images, double Sigma, MrImage Meta)> slices)
    {
        bool phaseLr = s.PhaseAxis == PhaseEncodeAxis.LeftRight;
        double sigma = slices.Count == 0 ? 0 : slices[0].Sigma;
        MrImage Magnitude(MrImage meta, Complex[] image) => meta with { Pixels = Orient(image.Select(c => (float)c.Magnitude).ToArray(), meta, phaseLr) };

        if (s.Kind == MrSequenceKind.DiffusionEpi)
        {
            for (int b = 0; b < s.BValues.Count; b++)
                yield return new MrSeriesResult(s, $"{s.Name} b={s.BValues[b]:0}", slices.Select(x => Magnitude(x.Meta, x.Images[b])).ToList(), s.BValues[b], false, sigma);
            if (s.BValues.Count >= 2)
            {
                double bHigh = s.BValues[^1];
                var adc = slices.Select(x =>
                {
                    var map = new float[x.Images[0].Length];
                    for (int i = 0; i < map.Length; i++)
                        map[i] = (float)(MrSignal.FitAdc(x.Images[0][i].Magnitude, x.Images[^1][i].Magnitude, bHigh) * 1e6); // 10⁻⁶ mm²/s
                    return x.Meta with { Pixels = Orient(map, x.Meta, phaseLr) };
                }).ToList();
                yield return new MrSeriesResult(s, $"{s.Name} ADC", adc, null, true, sigma);
            }
            yield break;
        }
        if (s.Kind == MrSequenceKind.SusceptibilityWeighted)
        {
            var swi = slices.Select(x =>
            {
                int rows = x.Images[0].Length / s.ReadoutMatrix;
                double[] weighted = SusceptibilityWeighting.Weighted(x.Images[0], s.ReadoutMatrix, rows);
                return x.Meta with { Pixels = Orient(weighted.Select(v => (float)v).ToArray(), x.Meta, phaseLr) };
            }).ToList();
            yield return new MrSeriesResult(s, s.Name, swi, null, false, sigma);
            yield return new MrSeriesResult(s, s.Name + " magnitude", slices.Select(x => Magnitude(x.Meta, x.Images[0])).ToList(), null, false, sigma);
            yield break;
        }
        yield return new MrSeriesResult(s, s.Name, slices.Select(x => Magnitude(x.Meta, x.Images[0])).ToList(), null, false, sigma);
    }

    /// <summary>
    /// The acquisition image is readout-fastest with phase encoding along its rows; for left–right phase encoding that is the
    /// transpose of the display orientation (rows anterior → posterior, columns right → left).
    /// </summary>
    private static float[] Orient(float[] acquired, MrImage meta, bool phaseLr)
    {
        if (!phaseLr) return acquired;
        // Acquired: ReadoutMatrix columns (AP) × PhaseMatrix rows (LR). Display: rows AP (= meta.Rows), columns LR (= meta.Columns).
        var display = new float[acquired.Length];
        for (int r = 0; r < meta.Columns; r++)          // acquisition row = LR index
            for (int c = 0; c < meta.Rows; c++)         // acquisition column = AP index
                display[c * meta.Columns + r] = acquired[r * meta.Rows + c];
        return display;
    }

    private static int Even(double value)
    {
        int n = (int)Math.Ceiling(value);
        return n % 2 == 0 ? n : n + 1;
    }
}
