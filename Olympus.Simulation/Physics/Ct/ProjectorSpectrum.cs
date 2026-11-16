namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The detected spectrum per detector channel for the analytic projector: per channel, energies (keV) and weights that sum to 1. A
/// spectrum from a 1 keV grid shares one energy list across channels (<see cref="HasSharedEnergies"/>); a spectrum reduced by
/// <see cref="SpectralQuadrature"/> has its own nodes per channel. For an energy-integrating detector the weight of a bin is
/// E·φ_channel(E) normalised (<see cref="EnergyIntegrating"/>).
/// </summary>
public sealed class ProjectorSpectrum
{
    private readonly double[]? _sharedEnergies;
    private readonly double[][] _energies; // [channel] (every entry is _sharedEnergies when shared)
    private readonly double[][] _weights;

    private ProjectorSpectrum(double[]? sharedEnergies, double[][] energies, double[][] weights)
    {
        _sharedEnergies = sharedEnergies;
        _energies = energies;
        _weights = weights;
    }

    private ProjectorSpectrum(double[] energies, double[][] weights)
        : this(energies, Enumerable.Repeat(energies, weights.Length).ToArray(), weights)
    {
    }

    /// <summary>True when every channel uses the same energies (<see cref="EnergiesKeV"/>).</summary>
    public bool HasSharedEnergies => _sharedEnergies is not null;

    /// <summary>The energies shared by every channel, keV; empty when each channel has its own nodes (see <see cref="ChannelEnergiesKeV"/>).</summary>
    public IReadOnlyList<double> EnergiesKeV => _sharedEnergies ?? [];

    /// <summary>Number of channels.</summary>
    public int Channels => _weights.Length;

    /// <summary>Energies of channel <paramref name="channel"/>, keV, one per weight.</summary>
    public ReadOnlySpan<double> ChannelEnergiesKeV(int channel) => _energies[channel];

    /// <summary>Weights of channel <paramref name="channel"/>, one per energy, summing to 1.</summary>
    public ReadOnlySpan<double> Weights(int channel) => _weights[channel];

    /// <summary>The largest number of energies of any channel.</summary>
    public int MaxEnergiesPerChannel => _energies.Max(e => e.Length);

    /// <summary>A spectrum with its own energies (keV) and weights per channel; weights are normalised to sum 1.</summary>
    public static ProjectorSpectrum PerChannel(IReadOnlyList<double[]> energiesKeV, IReadOnlyList<double[]> weights)
    {
        ArgumentNullException.ThrowIfNull(energiesKeV);
        ArgumentNullException.ThrowIfNull(weights);
        if (energiesKeV.Count == 0 || energiesKeV.Count != weights.Count)
            throw new ArgumentException("Every channel needs energies and weights.", nameof(weights));
        var e = new double[energiesKeV.Count][];
        var w = new double[energiesKeV.Count][];
        for (int c = 0; c < e.Length; c++)
        {
            if (energiesKeV[c].Length == 0 || energiesKeV[c].Length != weights[c].Length)
                throw new ArgumentException($"Channel {c}: energies and weights must be non-empty and the same length.", nameof(weights));
            if (energiesKeV[c].Any(x => !(x > 0.0) || !double.IsFinite(x))) throw new ArgumentException("Energies must be positive (keV).", nameof(energiesKeV));
            e[c] = energiesKeV[c].ToArray();
            w[c] = Normalised(weights[c], nameof(weights));
        }
        return new ProjectorSpectrum(null, e, w);
    }

    /// <summary>One energy for every channel (weight 1).</summary>
    public static ProjectorSpectrum Monoenergetic(double keV, int channels) => Shared([keV], [1.0], channels);

    /// <summary>The same weighted energies for every channel; weights are normalised to sum 1.</summary>
    public static ProjectorSpectrum Shared(IReadOnlyList<double> energiesKeV, IReadOnlyList<double> weights, int channels)
    {
        ArgumentNullException.ThrowIfNull(energiesKeV);
        ArgumentNullException.ThrowIfNull(weights);
        if (channels < 1) throw new ArgumentOutOfRangeException(nameof(channels), channels, "At least one channel is needed.");
        if (energiesKeV.Count == 0 || energiesKeV.Count != weights.Count)
            throw new ArgumentException("Energies and weights must be non-empty and the same length.", nameof(weights));
        double[] w = Normalised(weights.ToArray(), nameof(weights));
        if (energiesKeV.Any(e => !(e > 0.0))) throw new ArgumentException("Energies must be positive (keV).", nameof(energiesKeV));
        return new ProjectorSpectrum(energiesKeV.ToArray(), Enumerable.Repeat(w, channels).ToArray());
    }

    /// <summary>
    /// Energy-integrating weights E·φ(E) of each channel's spectrum after the bowtie (<see cref="CtBeam.ChannelSpectrum"/>); energies
    /// with no fluence in any channel are dropped.
    /// </summary>
    public static ProjectorSpectrum EnergyIntegrating(CtBeam beam)
    {
        ArgumentNullException.ThrowIfNull(beam);
        int n = beam.Geometry.Channels;
        double[][] all = Enumerable.Range(0, n).Select(c => beam.ChannelSpectrum(c).EnergyIntegratingWeights()).ToArray();
        IReadOnlyList<double> energies = beam.BeforeBowtie.EnergiesKeV;
        int[] keep = Enumerable.Range(0, energies.Count).Where(i => all.Any(w => w[i] > 0.0)).ToArray();
        return new ProjectorSpectrum(keep.Select(i => energies[i]).ToArray(),
            all.Select(w => Normalised(keep.Select(i => w[i]).ToArray(), nameof(beam))).ToArray());
    }

    /// <summary>
    /// Detected weights φ_c(E)·r(E) of each channel's spectrum after the bowtie, for a detector whose mean signal per incident photon of
    /// energy E is <paramref name="signalPerPhoton"/>(E) (e.g. the grid's primary transmission times the mean deposited energy, see
    /// <see cref="DetectorQuanta"/>; r(E) = E is <see cref="EnergyIntegrating(CtBeam)"/>); energies with no weight in any channel are dropped.
    /// </summary>
    public static ProjectorSpectrum Detected(CtBeam beam, Func<double, double> signalPerPhoton)
    {
        ArgumentNullException.ThrowIfNull(beam);
        ArgumentNullException.ThrowIfNull(signalPerPhoton);
        IReadOnlyList<double> energies = beam.BeforeBowtie.EnergiesKeV;
        double[] response = energies.Select(signalPerPhoton).ToArray();
        int n = beam.Geometry.Channels;
        double[][] all = Enumerable.Range(0, n).Select(c =>
        {
            IReadOnlyList<double> phi = beam.ChannelSpectrum(c).Fluence;
            return energies.Select((_, i) => phi[i] * response[i]).ToArray();
        }).ToArray();
        int[] keep = Enumerable.Range(0, energies.Count).Where(i => all.Any(w => w[i] > 0.0)).ToArray();
        return new ProjectorSpectrum(keep.Select(i => energies[i]).ToArray(),
            all.Select(w => Normalised(keep.Select(i => w[i]).ToArray(), nameof(beam))).ToArray());
    }

    private static double[] Normalised(double[] w, string name)
    {
        if (w.Any(x => !(x >= 0.0) || !double.IsFinite(x))) throw new ArgumentException("Weights must be finite and non-negative.", name);
        double sum = w.Sum();
        if (!(sum > 0.0)) throw new ArgumentException("Weights must not all be zero.", name);
        return w.Select(x => x / sum).ToArray();
    }
}

/// <summary>
/// Projection values (line integrals −ln(I/I₀), dimensionless) of one acquisition, stored as single precision:
/// index = (row · Views + view) · Channels + channel.
/// </summary>
public sealed class Sinogram
{
    /// <summary>Creates an all-zero sinogram for detector rows at isocentre z <paramref name="rowZMm"/> (mm).</summary>
    public Sinogram(IReadOnlyList<double> rowZMm, int views, int channels)
    {
        ArgumentNullException.ThrowIfNull(rowZMm);
        if (rowZMm.Count == 0 || views < 1 || channels < 1) throw new ArgumentException("A sinogram needs at least one row, view and channel.", nameof(rowZMm));
        RowZMm = rowZMm.ToArray();
        Views = views;
        Channels = channels;
        Values = new float[(long)RowZMm.Count * views * channels];
    }

    /// <summary>Isocentre z (mm, scanner frame) of each detector row.</summary>
    public IReadOnlyList<double> RowZMm { get; }

    /// <summary>Views per row.</summary>
    public int Views { get; }

    /// <summary>Channels per view.</summary>
    public int Channels { get; }

    /// <summary>All values, row-major as described on the type.</summary>
    public float[] Values { get; }

    /// <summary>The value at (<paramref name="row"/>, <paramref name="view"/>, <paramref name="channel"/>).</summary>
    public float this[int row, int view, int channel] => Values[Index(row, view, channel)];

    /// <summary>The flat index of (<paramref name="row"/>, <paramref name="view"/>, <paramref name="channel"/>) in <see cref="Values"/>.</summary>
    public long Index(int row, int view, int channel) => ((long)row * Views + view) * Channels + channel;

    /// <summary>A deep copy.</summary>
    public Sinogram Clone()
    {
        var copy = new Sinogram(RowZMm, Views, Channels);
        Values.AsSpan().CopyTo(copy.Values);
        return copy;
    }

    /// <summary>A copy of the <paramref name="count"/> rows from row <paramref name="first"/> (their z kept).</summary>
    public Sinogram Rows(int first, int count)
    {
        if (first < 0 || count < 1 || first + count > RowZMm.Count) throw new ArgumentOutOfRangeException(nameof(count), count, "The rows must lie inside the sinogram.");
        var part = new Sinogram(RowZMm.Skip(first).Take(count).ToArray(), Views, Channels);
        long rowLength = (long)Views * Channels;
        Array.Copy(Values, first * rowLength, part.Values, 0, count * rowLength);
        return part;
    }
}
