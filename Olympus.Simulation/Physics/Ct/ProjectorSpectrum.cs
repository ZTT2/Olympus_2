namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The detected spectrum per detector channel for the analytic projector: shared energies (keV) and, per channel, weights that sum to 1.
/// For an energy-integrating detector the weight of a bin is E·φ_channel(E) normalised (<see cref="EnergyIntegrating"/>).
/// </summary>
public sealed class ProjectorSpectrum
{
    private readonly double[] _energies;
    private readonly double[][] _weights;

    private ProjectorSpectrum(double[] energies, double[][] weights)
    {
        _energies = energies;
        _weights = weights;
    }

    /// <summary>Energies, keV.</summary>
    public IReadOnlyList<double> EnergiesKeV => _energies;

    /// <summary>Number of channels.</summary>
    public int Channels => _weights.Length;

    /// <summary>Weights of channel <paramref name="channel"/>, one per energy, summing to 1.</summary>
    public ReadOnlySpan<double> Weights(int channel) => _weights[channel];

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
    internal Sinogram(IReadOnlyList<double> rowZMm, int views, int channels)
    {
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

    internal long Index(int row, int view, int channel) => ((long)row * Views + view) * Channels + channel;
}
