using Olympus.Simulation.Materials;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Second-order (bone) beam-hardening correction, two-pass in the manner of Joseph and Spital (J. Comput. Assist. Tomogr. 2 (1978) 100).
/// <para><b>Model.</b> A ray through L_w mm of water and L_b mm of the reference bone (ICRU-44 cortical bone) has the polyenergetic
/// value p = −ln Σ_E w_c(E) exp(−Δμ_w L_w − Δμ_b L_b) (air-calibrated, per channel spectrum); the water correction maps it to
/// p_w = μ_ref·L_c(p) (<see cref="WaterBeamHardeningCorrection"/>), while the ideal value is μ_ref·L_w + μ_b,ref·L_b with μ_b,ref the
/// bone's effective μ under the reference spectrum (<see cref="CtNumberReference"/>, like μ_ref for water). Their difference Δ(p_w, L_b)
/// is fitted per channel by least squares to a polynomial Σ c_ij·b^i·x^j with i ≥ 1 and (i − 1) + j ≤ 4 (15 terms; b = L_b/10 mm, x = p_w/5) on
/// L_w = 0…<see cref="MaxWaterMm"/> by <see cref="WaterStepMm"/> and L_b = <see cref="BoneStepMm"/>…<see cref="MaxBoneMm"/>.</para>
/// <para><b>Passes.</b> In the first (water-corrected) image every pixel at or above <see cref="ThresholdHu"/> (and, weighted up linearly, those from <see cref="SoftThresholdStartHu"/>: D172) (above every soft-tissue
/// and plastic insert, below the ACR bone mimic; aluminium wires and steel or carbide beads above it are treated as bone too) gets
/// the bone-equivalent fraction f = (v − v_water)/(v_bone,1 − v_water), where v_bone,1 is the value the reference bone reads in a
/// water-corrected image: the slope of p_w per mm of bone that displaces water in a <see cref="TypicalWaterPathMm"/> path on the
/// central channel (so f is not biased low by the very hardening it corrects); other pixels get 0. Forward-projecting f
/// (<see cref="ImageForwardProjector"/>) gives L_b per ray, the projections become p_w + Δ(p_w, L_b) and the caller reconstructs again.
/// Off (the recipe toggle) is the teaching case: water-only correction, bone reads low and dark streaks join dense objects.</para>
/// </summary>
public sealed class BoneBeamHardeningCorrection
{
    /// <summary>Segmentation threshold of the first-pass image, HU: at and above it a pixel counts in full.</summary>
    public const double ThresholdHu = 300.0;

    /// <summary>
    /// Start of the soft threshold, HU (D172): from here to <see cref="ThresholdHu"/> a pixel's bone fraction is weighted up linearly,
    /// so bone that partial volume smears below the threshold in a thick slice (skull cut obliquely at the vertex and skull base) is
    /// still corrected; brain, blood and muscle stay below it.
    /// </summary>
    public const double SoftThresholdStartHu = 100.0;

    /// <summary>Water path at which the first-pass bone value is evaluated, mm (rays through the ACR bone cross 150–200 mm).</summary>
    public const double TypicalWaterPathMm = 200.0;

    /// <summary>Bone length of that evaluation, mm.</summary>
    public const double ProbeBoneMm = 10.0;

    /// <summary>Fit range and steps, mm.</summary>
    public const double MaxWaterMm = 400.0, WaterStepMm = 10.0, MaxBoneMm = 60.0, BoneStepMm = 5.0;

    private const int Degree = 4;
    private const int Terms = (Degree + 1) * (Degree + 2) / 2; // b^i·x^j with i ≥ 1 and (i − 1) + j ≤ Degree
    private const double BoneScaleMm = 10.0, ProjectionScale = 5.0;
    private const double MmPerCm = 10.0;
    private const double HuScale = 1000.0;

    private readonly double[][] _coefficients; // [channel][term]
    private readonly int _maxThreads;

    /// <summary>
    /// Fits the per-channel correction for <paramref name="spectrum"/> and its water correction <paramref name="water"/>; the bone is
    /// <paramref name="bone"/> with effective μ <paramref name="boneReferenceMuPerMm"/> (1/mm) under the reference spectrum.
    /// </summary>
    public BoneBeamHardeningCorrection(ProjectorSpectrum spectrum, WaterBeamHardeningCorrection water, PhantomMaterial bone, double boneReferenceMuPerMm,
        PhantomMaterial? world = null, int maxThreads = 0)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        ArgumentNullException.ThrowIfNull(water);
        ArgumentNullException.ThrowIfNull(bone);
        if (!(boneReferenceMuPerMm > 0.0)) throw new ArgumentOutOfRangeException(nameof(boneReferenceMuPerMm), "μ_b,ref must be positive (1/mm).");
        BoneReferenceMuPerMm = boneReferenceMuPerMm;
        _maxThreads = maxThreads;
        PhantomMaterial air = world ?? BuiltInMaterials.Air;
        double muRef = water.ReferenceMuPerMm;
        _coefficients = new double[spectrum.Channels][];
        var worst = new double[spectrum.Channels];
        Parallel.For(0, spectrum.Channels, Compute.ParallelLimits.Options(maxThreads), c =>
        {
            ReadOnlySpan<double> e = spectrum.ChannelEnergiesKeV(c), w = spectrum.Weights(c);
            var dw = new double[e.Length];
            var db = new double[e.Length];
            for (int i = 0; i < e.Length; i++)
            {
                double a = MaterialMixing.LinearAttenuationPerCm(air, e[i]);
                dw[i] = (MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, e[i]) - a) / MmPerCm;
                db[i] = (MaterialMixing.LinearAttenuationPerCm(bone, e[i]) - a) / MmPerCm;
            }
            var samples = new List<(double Pw, double Lb, double Delta)>();
            for (double lw = 0.0; lw <= MaxWaterMm + 1e-9; lw += WaterStepMm)
                for (double lb = BoneStepMm; lb <= MaxBoneMm + 1e-9; lb += BoneStepMm)
                {
                    double pw = muRef * water.WaterLengthMm(c, Polyenergetic(w, dw, db, lw, lb));
                    samples.Add((pw, lb, muRef * lw + boneReferenceMuPerMm * lb - pw));
                }
            double[] coef = LeastSquares(samples);
            _coefficients[c] = coef;
            foreach (var s in samples) worst[c] = Math.Max(worst[c], Math.Abs(Evaluate(coef, s.Pw, s.Lb) - s.Delta) / (boneReferenceMuPerMm * s.Lb));
            if (c == spectrum.Channels / 2)
            {
                double l = TypicalWaterPathMm - ProbeBoneMm;
                double pw = muRef * water.WaterLengthMm(c, Polyenergetic(w, dw, db, l, ProbeBoneMm));
                FirstPassBoneMuPerMm = (pw - muRef * l) / ProbeBoneMm;
            }
        });
        MaxRelativeFitError = worst.Max();
    }

    /// <summary>μ_b,ref, 1/mm.</summary>
    public double BoneReferenceMuPerMm { get; }

    /// <summary>The value (1/mm) the reference bone reads in a water-corrected image (see the type).</summary>
    public double FirstPassBoneMuPerMm { get; private set; }

    /// <summary>Worst |fit − Δ| over the fit samples, relative to μ_b,ref·L_b.</summary>
    public double MaxRelativeFitError { get; }

    /// <summary>The correction Δ added to water-corrected value <paramref name="pw"/> of <paramref name="channel"/> for <paramref name="boneMm"/> mm of bone.</summary>
    public double Correction(int channel, double pw, double boneMm) => boneMm > 0.0 ? Evaluate(_coefficients[channel], pw, boneMm) : 0.0;

    /// <summary>
    /// The bone-corrected copy of <paramref name="waterCorrected"/> given the first-pass image <paramref name="firstPassMu"/> (1/mm on
    /// <paramref name="grid"/>, one slice per sinogram row) and its <paramref name="calibration"/>; null when no pixel reaches the
    /// threshold (then the first pass is final).
    /// </summary>
    public Sinogram? Apply(Sinogram waterCorrected, float[] firstPassMu, ReconstructionGrid grid, FanBeamGeometry geometry, HuCalibration calibration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(waterCorrected);
        Sinogram? boneMm = BoneLengths(firstPassMu, grid, geometry, waterCorrected.RowZMm, calibration, cancellationToken);
        return boneMm is null ? null : Apply(waterCorrected, boneMm, cancellationToken);
    }

    /// <summary>
    /// Each ray's bone length L_b, mm, for sinogram rows at <paramref name="rowsZMm"/>: the forward projection of the first pass's
    /// bone-equivalent fraction (see the type); null when no pixel reaches the threshold.
    /// </summary>
    public Sinogram? BoneLengths(float[] firstPassMu, ReconstructionGrid grid, FanBeamGeometry geometry, IReadOnlyList<double> rowsZMm, HuCalibration calibration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(firstPassMu);
        ArgumentNullException.ThrowIfNull(calibration);
        float[] fraction = BoneFraction(firstPassMu, calibration);
        if (Array.TrueForAll(fraction, f => f == 0f)) return null;
        return ImageForwardProjector.Project(fraction, grid, geometry, rowsZMm, _maxThreads, cancellationToken);
    }

    /// <summary>
    /// The ray variances after the correction p = p_w + Δ(p_w, L_b) (5B review finding 5): (1 + ∂Δ/∂p_w)²·Var(p_w) at the noise-free
    /// water-corrected <paramref name="waterCorrectedMean"/>, L_b (<paramref name="boneMm"/>, from the first pass) not following the ray's
    /// own noise. The gain is 1.02–1.07 on rays through 5–20 mm of bone (central channel, 120 kV), so the iterative noise map folds it.
    /// </summary>
    public Sinogram FoldVariance(Sinogram variance, Sinogram waterCorrectedMean, Sinogram boneMm)
    {
        ArgumentNullException.ThrowIfNull(variance);
        ArgumentNullException.ThrowIfNull(waterCorrectedMean);
        ArgumentNullException.ThrowIfNull(boneMm);
        if (variance.Values.Length != waterCorrectedMean.Values.Length || variance.Values.Length != boneMm.Values.Length || variance.Channels != boneMm.Channels)
            throw new ArgumentException("Variance, mean and bone lengths must have the same layout.", nameof(boneMm));
        Sinogram folded = variance.Clone();
        int channels = variance.Channels;
        for (long i = 0; i < folded.Values.Length; i++)
        {
            float lb = boneMm.Values[i];
            if (!(lb > 0f)) continue;
            double gain = 1.0 + Slope(_coefficients[(int)(i % channels)], waterCorrectedMean.Values[i], lb);
            folded.Values[i] = (float)(variance.Values[i] * gain * gain);
        }
        return folded;
    }

    /// <summary>∂Δ/∂p_w of <paramref name="channel"/> at <paramref name="pw"/> and <paramref name="boneMm"/> mm of bone (0 without bone).</summary>
    public double CorrectionSlope(int channel, double pw, double boneMm) => boneMm > 0.0 ? Slope(_coefficients[channel], pw, boneMm) : 0.0;

    /// <summary>The bone-corrected copy of <paramref name="waterCorrected"/> for the rays' bone lengths <paramref name="boneMm"/> (<see cref="BoneLengths"/>).</summary>
    public Sinogram Apply(Sinogram waterCorrected, Sinogram boneMm, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(waterCorrected);
        ArgumentNullException.ThrowIfNull(boneMm);
        if (boneMm.Values.Length != waterCorrected.Values.Length) throw new ArgumentException("One bone length per ray.", nameof(boneMm));
        Sinogram output = waterCorrected.Clone();
        int channels = waterCorrected.Channels;
        var po = Compute.ParallelLimits.Options(_maxThreads, cancellationToken);
        Parallel.For(0, waterCorrected.RowZMm.Count * waterCorrected.Views, po, rv =>
        {
            long start = (long)rv * channels;
            for (int c = 0; c < channels; c++)
            {
                float lb = boneMm.Values[start + c];
                if (lb > 0f) output.Values[start + c] = (float)(waterCorrected.Values[start + c] + Correction(c, waterCorrected.Values[start + c], lb));
            }
        });
        return output;
    }

    /// <summary>Bone-equivalent fraction per pixel (see the type).</summary>
    public float[] BoneFraction(float[] firstPassMu, HuCalibration calibration)
    {
        ArgumentNullException.ThrowIfNull(firstPassMu);
        ArgumentNullException.ThrowIfNull(calibration);
        double vw = calibration.WaterPerMm, perHu = (vw - calibration.AirPerMm) / HuScale, scale = FirstPassBoneMuPerMm - vw;
        double threshold = vw + ThresholdHu * perHu, start = vw + SoftThresholdStartHu * perHu;
        if (!(scale > 0.0)) throw new InvalidOperationException("The first-pass bone value does not exceed water.");
        var f = new float[firstPassMu.Length];
        for (int i = 0; i < f.Length; i++)
        {
            double v = firstPassMu[i];
            if (v >= threshold) f[i] = (float)((v - vw) / scale);
            else if (v > start) f[i] = (float)((v - vw) / scale * (v - start) / (threshold - start));
        }
        return f;
    }

    private static double Polyenergetic(ReadOnlySpan<double> w, double[] dw, double[] db, double lw, double lb)
    {
        double sum = 0.0;
        for (int i = 0; i < w.Length; i++) sum += w[i] * Math.Exp(-dw[i] * lw - db[i] * lb);
        return -Math.Log(sum);
    }

    private static void Basis(double pw, double lb, Span<double> phi)
    {
        double b = lb / BoneScaleMm, x = pw / ProjectionScale, bi = b;
        int k = 0;
        for (int i = 1; i <= Degree + 1; i++, bi *= b)
        {
            double term = bi;
            for (int j = 0; j + i - 1 <= Degree; j++, term *= x) phi[k++] = term;
        }
    }

    private static double Evaluate(double[] coef, double pw, double lb)
    {
        Span<double> phi = stackalloc double[Terms];
        Basis(pw, lb, phi);
        double s = 0.0;
        for (int k = 0; k < Terms; k++) s += coef[k] * phi[k];
        return s;
    }

    /// <summary>∂/∂p_w of <see cref="Evaluate"/>: each term b^i·x^j gives j·b^i·x^(j−1)/<see cref="ProjectionScale"/> (x = p_w/5).</summary>
    private static double Slope(double[] coef, double pw, double lb)
    {
        double b = lb / BoneScaleMm, x = pw / ProjectionScale, bi = b, s = 0.0;
        int k = 0;
        for (int i = 1; i <= Degree + 1; i++, bi *= b)
        {
            double xPower = 1.0; // x^(j−1) for the term of power j
            for (int j = 0; j + i - 1 <= Degree; j++, k++)
            {
                if (j == 0) continue;
                s += coef[k] * j * bi * xPower;
                xPower *= x;
            }
        }
        return s / ProjectionScale;
    }

    /// <summary>Least-squares coefficients by the normal equations (Gaussian elimination with partial pivoting; the basis is scaled to O(1)).</summary>
    private static double[] LeastSquares(List<(double Pw, double Lb, double Delta)> samples)
    {
        var a = new double[Terms, Terms + 1];
        Span<double> phi = stackalloc double[Terms];
        foreach (var (pw, lb, delta) in samples)
        {
            Basis(pw, lb, phi);
            for (int i = 0; i < Terms; i++)
            {
                for (int j = 0; j < Terms; j++) a[i, j] += phi[i] * phi[j];
                a[i, Terms] += phi[i] * delta;
            }
        }
        for (int col = 0; col < Terms; col++)
        {
            int pivot = col;
            for (int r = col + 1; r < Terms; r++) if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
            for (int j = 0; j <= Terms; j++) (a[col, j], a[pivot, j]) = (a[pivot, j], a[col, j]);
            for (int r = 0; r < Terms; r++)
            {
                if (r == col) continue;
                double factor = a[r, col] / a[col, col];
                for (int j = col; j <= Terms; j++) a[r, j] -= factor * a[col, j];
            }
        }
        var x = new double[Terms];
        for (int i = 0; i < Terms; i++) x[i] = a[i, Terms] / a[i, i];
        return x;
    }

}
