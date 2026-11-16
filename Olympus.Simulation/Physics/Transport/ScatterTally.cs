namespace Olympus.Simulation.Physics.Transport;

/// <summary>Detector response per detected photon of energy E (keV): 1 for a photon-counting detector, E for an energy-integrating one.</summary>
public delegate double ScatterResponse(double keV);

/// <summary>Transmission of an anti-scatter grid (or any angular acceptance) for a photon reaching bin <paramref name="bin"/> along unit <paramref name="direction"/>.</summary>
public delegate double ScatterAcceptance(int bin, Geometry.Vec3 direction);

/// <summary>Built-in detector responses.</summary>
public static class ScatterResponses
{
    /// <summary>Photon counting: every photon counts 1.</summary>
    public static ScatterResponse PhotonCounting { get; } = _ => 1.0;

    /// <summary>Ideal energy integration: a photon counts its energy (keV).</summary>
    public static ScatterResponse EnergyIntegrating { get; } = e => e;
}

/// <summary>Monte Carlo scatter settings.</summary>
public sealed record MonteCarloScatterOptions
{
    /// <summary>Forced detection scores to a random subset of this many bins per collision with weight N/k (≤ 0 or ≥ N = every bin).</summary>
    public int ForcedDetectionBins { get; init; } = 16;

    /// <summary>Photons below this energy are absorbed locally, keV.</summary>
    public double CutoffKeV { get; init; } = 5.0;

    /// <summary>Histories per batch; a batch is the unit of parallel work, of the random stream and of the half split.</summary>
    public int HistoriesPerBatch { get; init; } = 2048;

    /// <summary>Russian roulette below this fraction of the starting weight.</summary>
    public double RouletteWeightFraction { get; init; } = 0.05;

    /// <summary>Survival probability of the roulette (survivors' weight is divided by it).</summary>
    public double RouletteSurvival { get; init; } = 0.2;

    /// <summary>Also tally uncollided photons that cross the detector (validation of the transport; costs a little time).</summary>
    public bool TallyUncollided { get; init; }

    /// <summary>At most this many threads (≤ 0 = all cores). Results do not depend on it.</summary>
    public int MaxDegreeOfParallelism { get; init; }

    /// <summary>The purpose the random numbers are drawn for (an acquisition's scatter, or kernel generation; part of every Philox key).</summary>
    public Rng.PhiloxDomain RandomDomain { get; init; } = Rng.PhiloxDomain.MonteCarloScatter;
}

/// <summary>
/// Summed scores of a set of histories, per detector bin, in response units per mm² per emitted photon per steradian (divide by
/// <see cref="Histories"/> for the mean): all scatter, the once-scattered part, and (when tallied) the uncollided crossings.
/// </summary>
public sealed class ScatterTally
{
    /// <summary>An empty tally for <paramref name="bins"/> bins.</summary>
    public ScatterTally(int bins)
    {
        Scatter = new double[bins];
        SingleScatter = new double[bins];
        Uncollided = new double[bins];
    }

    /// <summary>Scatter score per bin (all orders).</summary>
    public double[] Scatter { get; }

    /// <summary>Score of photons scattered exactly once.</summary>
    public double[] SingleScatter { get; }

    /// <summary>Uncollided crossings per bin (zero unless tallied).</summary>
    public double[] Uncollided { get; }

    /// <summary>Histories summed.</summary>
    public long Histories { get; set; }

    /// <summary>Real collisions summed.</summary>
    public long RealCollisions { get; set; }

    /// <summary>Adds <paramref name="other"/> bin by bin (callers add in a fixed order so the sum is reproducible).</summary>
    public void Add(ScatterTally other)
    {
        ArgumentNullException.ThrowIfNull(other);
        for (int i = 0; i < Scatter.Length; i++)
        {
            Scatter[i] += other.Scatter[i];
            SingleScatter[i] += other.SingleScatter[i];
            Uncollided[i] += other.Uncollided[i];
        }
        Histories += other.Histories;
        RealCollisions += other.RealCollisions;
    }

    /// <summary>Mean scatter per history and bin.</summary>
    public double[] MeanScatter() => Mean(Scatter);

    /// <summary>Mean once-scattered score per history and bin.</summary>
    public double[] MeanSingleScatter() => Mean(SingleScatter);

    /// <summary>Mean uncollided score per history and bin.</summary>
    public double[] MeanUncollided() => Mean(Uncollided);

    private double[] Mean(double[] a)
    {
        double s = Histories > 0 ? 1.0 / Histories : 0.0;
        return a.Select(v => v * s).ToArray();
    }
}
