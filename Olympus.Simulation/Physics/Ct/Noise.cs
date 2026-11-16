using Olympus.Simulation.Rng;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>The settings of one noise realisation: technique, slice thickness, seed, electronic noise and the rotation index.</summary>
/// <param name="MAs">Tube current-time product per rotation, mAs.</param>
/// <param name="SliceThicknessMm">Slice (collimated row) thickness at the isocentre, mm: the photons per channel scale with it.</param>
/// <param name="Seed">Seed (the Philox key).</param>
/// <param name="ElectronicNoiseSigmaCounts">Electronic noise σ, counts (0 = none).</param>
/// <param name="Rotation">Rotation index (0 for a single axial rotation).</param>
public sealed record NoiseSettings(double MAs, double SliceThicknessMm, ulong Seed, double ElectronicNoiseSigmaCounts, int Rotation = 0);

/// <summary>
/// Quantum and electronic noise on noise-free line integrals p (<see cref="DetectorQuanta"/> gives the photons and quanta).
/// For a ray: incident photons N = I_c·mAs·T, noise-equivalent quanta Q = N·q(p), air-scan quanta Q₀ = N·q(0). The signal is in counts
/// scaled so that the (noise-free) air scan reads Q₀: mean S̄ = Q₀·e^(−p). A quanta count n ~ Poisson(Q) is drawn, exactly (inversion)
/// below <see cref="PoissonExactBelowQuanta"/> and as Q + √Q·z₁ above (the Gaussian approximation), so S = S̄·n/Q has the compound-
/// Poisson variance S̄²/Q; the electronic noise σ_e·z₂ is added in counts. S is clamped to a floor of <see cref="MinimumSignalCounts"/>
/// count before the log (a photon-starved or negative reading would give −ln(0) = ∞ or NaN; one count is about the smallest
/// signal the electronics resolve, and it caps p at ln Q₀), and p' = −ln(S/Q₀). The random numbers of ray (rotation, row, view,
/// channel) come from Philox4x32-10 blocks with key = Philox4x32.Key(seed, Noise) and counter = (draw, channel, view, row + rotation·2²⁰): every value is a
/// pure function of its ray and the seed, so the output is bit-identical for any thread count and can be regenerated from the
/// noise-free primary at any time.
/// </summary>
public static class QuantumNoise
{
    /// <summary>Below this many quanta the Poisson draw is exact (inversion); above it the Gaussian approximation is used.</summary>
    public const double PoissonExactBelowQuanta = 64.0;

    /// <summary>Floor of the signal before the log, counts.</summary>
    public const double MinimumSignalCounts = 1.0;

    /// <summary>Rows per rotation in the Philox counter (row + rotation·2²⁰).</summary>
    public const int RowBits = 20;

    private const int MaxPoissonSteps = 4096;
    private const double TwoPi = 2.0 * Math.PI;

    /// <summary>A noisy copy of <paramref name="mean"/> (noise-free p) for <paramref name="quanta"/> and <paramref name="settings"/>.</summary>
    public static Sinogram Apply(Sinogram mean, DetectorQuanta quanta, NoiseSettings settings, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mean);
        ArgumentNullException.ThrowIfNull(quanta);
        ArgumentNullException.ThrowIfNull(settings);
        if (quanta.Channels != mean.Channels) throw new ArgumentException("The quanta tables do not match the sinogram's channels.", nameof(quanta));
        if (!(settings.MAs > 0.0) || !(settings.SliceThicknessMm > 0.0)) throw new ArgumentOutOfRangeException(nameof(settings), "mAs and slice thickness must be positive.");
        if (!(settings.ElectronicNoiseSigmaCounts >= 0.0)) throw new ArgumentOutOfRangeException(nameof(settings), "Electronic noise must not be negative.");
        if (mean.RowZMm.Count >= 1 << RowBits) throw new ArgumentException("Too many rows for the noise counter.", nameof(mean));
        Sinogram output = mean.Clone();
        int views = mean.Views, channels = mean.Channels;
        double scale = settings.MAs * settings.SliceThicknessMm;
        var incident = new double[channels];
        var airQuanta = new double[channels];
        for (int c = 0; c < channels; c++)
        {
            incident[c] = quanta.IncidentPhotonsPerMasPerMm(c) * scale;
            airQuanta[c] = incident[c] * quanta.QuantaPerIncidentPhoton(c, 0.0);
        }
        var po = new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
        Parallel.For(0, mean.RowZMm.Count * views, po, rv =>
        {
            int row = rv / views, view = rv % views;
            long start = (long)rv * channels;
            for (int c = 0; c < channels; c++)
            {
                double p = mean.Values[start + c];
                double q = incident[c] * quanta.QuantaPerIncidentPhoton(c, p);
                output.Values[start + c] = (float)NoisyValue(p, q, airQuanta[c], settings, row, view, c);
            }
        });
        return output;
    }

    /// <summary>
    /// The noisy line integral of one ray: noise-free <paramref name="p"/>, quanta <paramref name="quanta"/>, air-scan quanta
    /// <paramref name="airQuanta"/> (see the type).
    /// </summary>
    public static double NoisyValue(double p, double quanta, double airQuanta, NoiseSettings settings, int row, int view, int channel)
    {
        ArgumentNullException.ThrowIfNull(settings);
        (uint k0, uint k1) = Philox4x32.Key(settings.Seed, PhiloxDomain.Noise);
        uint c3 = (uint)row | ((uint)settings.Rotation << RowBits);
        PhiloxBlock b = Philox4x32.Block(0, (uint)channel, (uint)view, c3, k0, k1);
        double u1 = Philox4x32.ToUnitDouble(b.X0, b.X1), u2 = Philox4x32.ToUnitDouble(b.X2, b.X3);
        double r = Math.Sqrt(-2.0 * Math.Log(u1));
        double z1 = r * Math.Cos(TwoPi * u2), z2 = r * Math.Sin(TwoPi * u2);
        double meanSignal = airQuanta * Math.Exp(-p);
        double signal;
        if (!(quanta > 0.0) || !double.IsFinite(quanta))
            signal = 0.0;
        else if (quanta >= PoissonExactBelowQuanta)
            signal = meanSignal * (quanta + Math.Sqrt(quanta) * z1) / quanta;
        else
        {
            PhiloxBlock b2 = Philox4x32.Block(1, (uint)channel, (uint)view, c3, k0, k1);
            signal = meanSignal * Poisson(quanta, Philox4x32.ToUnitDouble(b2.X0, b2.X1)) / quanta;
        }
        signal += settings.ElectronicNoiseSigmaCounts * z2;
        if (!(signal >= MinimumSignalCounts)) signal = MinimumSignalCounts; // also catches NaN
        return -Math.Log(signal / airQuanta);
    }

    /// <summary>Poisson draw of mean <paramref name="lambda"/> by inversion of the cumulative distribution with uniform <paramref name="u"/> in (0, 1].</summary>
    public static int Poisson(double lambda, double u)
    {
        double pk = Math.Exp(-lambda), cdf = pk;
        int k = 0;
        while (u > cdf && k < MaxPoissonSteps)
        {
            k++;
            pk *= lambda / k;
            cdf += pk;
            if (pk == 0.0 && k > lambda) break; // the tail is exhausted in double precision
        }
        return k;
    }
}
