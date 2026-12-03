using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// The flat panel's readout of an expected energy image: quantum noise (Poisson in the absorbed energy: variance Σ N·R² divided by the
/// Swank factor, drawn as Gaussian per pixel), then the scintillator's light spread (a separable exponential line spread fitted so that,
/// with the pixel aperture, the presampled MTF at 1 cycle/mm equals <see cref="DxReference.PanelMtfAt1PerMm"/>), which also correlates
/// the noise. Dark (electronic) noise is left out: on a working panel it is offset/gain corrected and small (the user's instruction,
/// 2026-12-02; panel faults belong to Sim Physics, backlog ADD-017). Values are receptor air kerma under RQA5 (µGy), the quantity the
/// exposure index is defined on (IEC 62494-1), so the for-processing image is linear in receptor dose.
/// </summary>
public sealed class FlatPanelDetector
{
    /// <summary>Half-width of the blur kernel, in exponential lengths.</summary>
    private const double KernelLengths = 8.0;

    private readonly double[] _kernel;

    /// <summary>A panel of <paramref name="pitchMm"/> pixels whose presampled MTF at 1 cycle/mm is <paramref name="mtfAt1PerMm"/>.</summary>
    public FlatPanelDetector(CsiReceptor receptor, double pitchMm, double mtfAt1PerMm)
    {
        ArgumentNullException.ThrowIfNull(receptor);
        if (!(pitchMm > 0)) throw new ArgumentOutOfRangeException(nameof(pitchMm), pitchMm, "The pitch must be positive.");
        if (!(mtfAt1PerMm > 0 && mtfAt1PerMm < 1)) throw new ArgumentOutOfRangeException(nameof(mtfAt1PerMm), mtfAt1PerMm, "The MTF is in (0, 1).");
        Receptor = receptor;
        PitchMm = pitchMm;
        // Pixel aperture (100 % fill assumed): |sinc(π a f)|. Scintillator: exponential LSF e^{-|x|/b}/(2b) ↔ 1/(1 + (2π b f)²).
        double scint = mtfAt1PerMm / Math.Abs(Sinc(Math.PI * pitchMm));
        if (!(scint < 1)) throw new ArgumentException("The MTF at 1 cycle/mm is above what the pixel aperture alone allows.", nameof(mtfAt1PerMm));
        ExponentialLengthMm = Math.Sqrt(1.0 / scint - 1.0) / (2.0 * Math.PI);
        _kernel = Kernel(ExponentialLengthMm / pitchMm);
        SignalPerMicroGray = Rqa5SignalPerMicroGray(receptor);
    }

    /// <summary>The DRX Plus 3543C-like panel of <see cref="DxReference"/>.</summary>
    public static FlatPanelDetector Reference(CsiReceptor receptor) => new(receptor, DxReference.PanelPitchMm.Value, DxReference.PanelMtfAt1PerMm.Value);

    /// <summary>The receptor's energy response.</summary>
    public CsiReceptor Receptor { get; }

    /// <summary>Pixel pitch, mm.</summary>
    public double PitchMm { get; }

    /// <summary>Exponential length b of the scintillator's line spread, mm.</summary>
    public double ExponentialLengthMm { get; }

    /// <summary>Energy left per mm² of receptor per µGy of RQA5 receptor air kerma, keV (the exposure index calibration).</summary>
    public double SignalPerMicroGray { get; }

    /// <summary>Presampled MTF at <paramref name="cyclesPerMm"/> (scintillator × aperture).</summary>
    public double Mtf(double cyclesPerMm)
    {
        double s = 2.0 * Math.PI * ExponentialLengthMm * cyclesPerMm;
        return Math.Abs(Sinc(Math.PI * PitchMm * cyclesPerMm)) / (1.0 + s * s);
    }

    /// <summary>The kernel's taps (sums to 1), for tests.</summary>
    internal IReadOnlyList<double> KernelTaps => _kernel;

    /// <summary>
    /// Reads out an image: <paramref name="meanKeV"/> and <paramref name="secondMomentKeV2"/> are the expected energy per pixel and Σ N·R²
    /// (already for the exposure's mAs). Returns RQA5 receptor air kerma per pixel (µGy), with quantum noise when <paramref name="noise"/>.
    /// </summary>
    public float[] Read(int columns, int rows, float[] meanKeV, float[] secondMomentKeV2, bool noise, ulong seed, int maxDegreeOfParallelism = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meanKeV);
        ArgumentNullException.ThrowIfNull(secondMomentKeV2);
        int n = columns * rows;
        if (meanKeV.Length != n || secondMomentKeV2.Length != n) throw new ArgumentException("The image sizes differ.");
        double perPixel = SignalPerMicroGray * PitchMm * PitchMm; // keV per µGy per pixel
        var image = new float[n];
        ParallelOptions po = ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken);
        Parallel.For(0, rows, po, row =>
        {
            var rng = new System.Random(HashCode.Combine(seed, row));
            for (int c = 0; c < columns; c++)
            {
                int i = row * columns + c;
                double v = meanKeV[i];
                if (noise) v += Math.Sqrt(Math.Max(0.0, secondMomentKeV2[i]) / Receptor.SwankFactor) * Gaussian(rng);
                image[i] = (float)(v / perPixel);
            }
        });
        return BlurSeparable(image, columns, rows, po);
    }

    /// <summary>RQA5 (70 kV, 21 mm Al added) energy left per mm² of receptor per µGy of incident air kerma, keV.</summary>
    public static double Rqa5SignalPerMicroGray(CsiReceptor receptor)
    {
        ArgumentNullException.ThrowIfNull(receptor);
        // The RQA5 beam is defined at the receptor (HVL 6.8 mm Al); the tube's own filtration is small beside the 21 mm added.
        XraySpectrum rqa5 = TubeBeam.PerMasAt1m(new TubeTechnique(DxReference.Rqa5Kv.Value, DxReference.RoomAnodeAngleDeg.Value,
            DxReference.Rqa5AddedAlMm.Value + DxReference.RoomTubeInherentAlMm.Value + DxReference.RoomCollimatorAlMm.Value));
        double kerma = TubeBeam.AirKermaMicroGray(rqa5);
        double energy = 0.0;
        for (int i = 0; i < rqa5.EnergiesKeV.Count; i++) energy += rqa5.Fluence[i] * receptor.AbsorbedKeV(rqa5.EnergiesKeV[i]);
        return energy / kerma;
    }

    private float[] BlurSeparable(float[] a, int columns, int rows, ParallelOptions po)
    {
        int h = _kernel.Length / 2;
        var tmp = new float[a.Length];
        Parallel.For(0, rows, po, r =>
        {
            int b = r * columns;
            for (int c = 0; c < columns; c++)
            {
                double s = 0.0;
                for (int k = -h; k <= h; k++) s += _kernel[k + h] * a[b + Math.Clamp(c + k, 0, columns - 1)];
                tmp[b + c] = (float)s;
            }
        });
        var o = new float[a.Length];
        Parallel.For(0, rows, po, r =>
        {
            for (int c = 0; c < columns; c++)
            {
                double s = 0.0;
                for (int k = -h; k <= h; k++) s += _kernel[k + h] * tmp[Math.Clamp(r + k, 0, rows - 1) * columns + c];
                o[r * columns + c] = (float)s;
            }
        });
        return o;
    }

    /// <summary>Sampled exponential line spread of length <paramref name="bPixels"/>: each tap the integral over its pixel, normalised to 1.</summary>
    private static double[] Kernel(double bPixels)
    {
        int h = Math.Max(1, (int)Math.Ceiling(KernelLengths * bPixels));
        var k = new double[2 * h + 1];
        double Cdf(double x) => x < 0 ? 0.5 * Math.Exp(x / bPixels) : 1.0 - 0.5 * Math.Exp(-x / bPixels);
        for (int i = -h; i <= h; i++) k[i + h] = Cdf(i + 0.5) - Cdf(i - 0.5);
        double sum = k.Sum();
        for (int i = 0; i < k.Length; i++) k[i] /= sum;
        return k;
    }

    private static double Sinc(double x) => Math.Abs(x) < 1e-12 ? 1.0 : Math.Sin(x) / x;

    private static double Gaussian(System.Random rng)
    {
        double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
