using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>Settings of a dose run.</summary>
public sealed record DoseSimulationOptions
{
    /// <summary>Histories per batch; a batch is the unit of parallel work and of the random stream.</summary>
    public int HistoriesPerBatch { get; init; } = 8192;

    /// <summary>Photons below this energy are absorbed locally, keV.</summary>
    public double CutoffKeV { get; init; } = 5.0;

    /// <summary>Russian roulette below this fraction of the starting weight.</summary>
    public double RouletteWeightFraction { get; init; } = 0.05;

    /// <summary>Survival probability of the roulette.</summary>
    public double RouletteSurvival { get; init; } = 0.2;

    /// <summary>
    /// True: a full axial rotation, the gantry angle of each history uniform on [0, 2π) about the z axis. False: the source stays at
    /// view 0 (a stationary exposure).
    /// </summary>
    public bool FullRotation { get; init; } = true;

    /// <summary>Stop every photon at its first real collision (primary only: the uncollided fluence, for checks against closed forms).</summary>
    public bool PrimaryOnly { get; init; }

    /// <summary>Batches run in parallel and summed before the next wave (memory bound only; the result does not depend on it). ≤ 0 = 4 × cores.</summary>
    public int BatchesPerWave { get; init; }

    /// <summary>At most this many threads (≤ 0 = all cores). Results do not depend on it.</summary>
    public int MaxDegreeOfParallelism { get; init; }
}

/// <summary>
/// The separate Monte Carlo dose run of a CT exposure, on the same transport engine as the scatter estimate (Woodcock tracking on a
/// <see cref="TransportGrid"/>, bound-electron Compton and Rayleigh sampling of <see cref="TransportMaterial"/>, photoelectric
/// absorption by survival biasing, Russian roulette, Philox streams per batch): primary and scattered photons from the
/// <see cref="ScatterSource"/> at view 0, turned about the z axis by a gantry angle drawn per history for a full rotation, scored by an
/// <see cref="IDoseTally"/>. Batches are summed in batch order, so a seed gives the same result whatever the thread count.
/// </summary>
public sealed class DoseSimulation
{
    /// <summary>Histories between cancellation checks inside a batch.</summary>
    private const int CancelCheckInterval = 256;

    /// <summary>Start a tracked photon this far inside the grid surface, mm.</summary>
    private const double EntryNudgeMm = 1e-7;

    /// <summary>Batches per wave per core when <see cref="DoseSimulationOptions.BatchesPerWave"/> is not set.</summary>
    private const int WaveBatchesPerCore = 4;

    /// <summary>Creates a run of <paramref name="source"/> (its view-0 placement) through <paramref name="grid"/>.</summary>
    public DoseSimulation(TransportGrid grid, ScatterSource source, DoseSimulationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(source);
        Grid = grid;
        Source = source;
        Options = options ?? new DoseSimulationOptions();
        if (Options.HistoriesPerBatch < 1) throw new ArgumentOutOfRangeException(nameof(options), "HistoriesPerBatch must be positive.");
    }

    /// <summary>The transport grid.</summary>
    public TransportGrid Grid { get; }

    /// <summary>The source at view 0.</summary>
    public ScatterSource Source { get; }

    /// <summary>The settings.</summary>
    public DoseSimulationOptions Options { get; }

    /// <summary>
    /// Runs <paramref name="batches"/> batches of stream group <paramref name="group"/>; <paramref name="newTally"/> makes the (empty)
    /// tally of one batch and <paramref name="add"/> folds it into the result, in batch order. Throws
    /// <see cref="OperationCanceledException"/> within <see cref="CancelCheckInterval"/> histories of cancellation.
    /// </summary>
    public void Run<T>(ulong seed, int group, int batches, Func<T> newTally, Action<T> add, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default) where T : IDoseTally
    {
        ArgumentNullException.ThrowIfNull(newTally);
        ArgumentNullException.ThrowIfNull(add);
        if (batches < 0) throw new ArgumentOutOfRangeException(nameof(batches), "Batch count must not be negative.");
        int threads = Options.MaxDegreeOfParallelism > 0 ? Options.MaxDegreeOfParallelism : Environment.ProcessorCount;
        int wave = Options.BatchesPerWave > 0 ? Options.BatchesPerWave : WaveBatchesPerCore * Environment.ProcessorCount;
        var po = new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = cancellationToken };
        for (int first = 0; first < batches; first += wave)
        {
            int count = Math.Min(wave, batches - first);
            var tallies = new T[count];
            try
            {
                Parallel.For(0, count, po, i =>
                {
                    ulong stream = ((ulong)(uint)group << 32) | (uint)(first + i);
                    T t = newTally();
                    RunBatch(seed, stream, t, cancellationToken);
                    tallies[i] = t;
                });
            }
            catch (AggregateException e) when (cancellationToken.IsCancellationRequested && e.InnerExceptions.All(x => x is OperationCanceledException))
            {
                throw new OperationCanceledException(cancellationToken);
            }
            foreach (T t in tallies) add(t);
            progress?.Report((double)(first + count) / batches);
        }
    }

    /// <summary>Runs <paramref name="batches"/> batches into one <see cref="DoseTally"/> made by <paramref name="newTally"/>.</summary>
    public DoseTally Run(ulong seed, int group, int batches, Func<DoseTally> newTally, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(newTally);
        DoseTally sum = newTally();
        Run(seed, group, batches, newTally, t => sum.Add(t), progress, cancellationToken);
        return sum;
    }

    private void RunBatch<T>(ulong seed, ulong stream, T tally, CancellationToken ct) where T : IDoseTally
    {
        var rng = new TransportRandom(seed, stream, Rng.PhiloxDomain.Dose);
        var s = new Scratch(Grid.Materials.Count);
        ScatterSource src = Source;
        double area = src.ApertureAreaMm2, d = src.ApertureDistanceMm;
        for (int h = 0; h < Options.HistoriesPerBatch; h++)
        {
            if (h % CancelCheckInterval == 0) ct.ThrowIfCancellationRequested();
            double a = (2.0 * rng.Next() - 1.0) * src.HalfWidth1Mm, b = (2.0 * rng.Next() - 1.0) * src.HalfWidth2Mm;
            int sb = src.SpectrumBin(a);
            double e = src.Spectrum.Sample(sb, ref rng);
            Vec3 dir = src.Axis * d + src.Axis1 * a + src.Axis2 * b;
            double r = dir.Length;
            double cosT = d / r, w0 = area * cosT * cosT * cosT / (d * d) * src.Spectrum.Fluence(sb);
            double beta = Options.FullRotation ? 2.0 * Math.PI * rng.Next() : 0.0;
            var rot = new Rotation(beta);
            Transport(ref rng, tally, s, rot, rot.Apply(src.PositionMm), rot.Apply(dir * (1.0 / r)), e, w0);
        }
        tally.Histories += Options.HistoriesPerBatch;
    }

    private void Transport<T>(ref TransportRandom rng, T tally, Scratch s, Rotation rot, Vec3 start, Vec3 u, double e, double w0) where T : IDoseTally
    {
        if (!Grid.Clip(start, u, 0.0, double.PositiveInfinity, out double tIn, out _))
        {
            tally.Flight(start, u, double.PositiveInfinity, e, w0);
            tally.Escape(rot.Undo(start), rot.UndoDirection(u), e, w0, false);
            return;
        }
        tally.Flight(start, u, tIn + EntryNudgeMm, e, w0);
        Vec3 p = start + u * (tIn + EntryNudgeMm);
        double w = w0;
        bool scattered = false;
        SetEnergy(s, e);
        while (true)
        {
            Vec3 from = p;
            if (!Grid.Track(ref p, u, s.MuPerDensity, ref rng, out int voxel))
            {
                tally.Flight(from, u, double.PositiveInfinity, e, w);
                tally.Escape(rot.Undo(p), rot.UndoDirection(u), e, w, scattered);
                return;
            }
            tally.Flight(from, u, (p - from).Length, e, w);
            if (Options.PrimaryOnly) return;
            int n = Grid.VoxelPairs(voxel, s.PairMaterial, s.PairDensity);
            double coh = 0.0, inc = 0.0, tot = 0.0;
            for (int j = 0; j < n; j++)
            {
                TransportMaterial m = Grid.Materials[s.PairMaterial[j]];
                s.PairCoh[j] = s.PairDensity[j] * m.Coherent(e);
                s.PairInc[j] = s.PairDensity[j] * m.Incoherent(e);
                coh += s.PairCoh[j];
                inc += s.PairInc[j];
                tot += s.PairDensity[j] * s.MassAtt[s.PairMaterial[j]];
            }
            if (!(tot > 0)) return;
            // photoelectric absorption by survival biasing: the absorbed share of the weight leaves its energy here
            double survive = (coh + inc) / tot;
            tally.Deposit(voxel, w * (1.0 - survive) * e);
            w *= survive;
            double pick = rng.Next() * (coh + inc), c;
            bool compton = pick < inc;
            double acc = 0.0;
            int jm = n - 1;
            for (int j = 0; j < n; j++)
            {
                acc += compton ? s.PairInc[j] : s.PairCoh[j];
                if ((compton ? pick : pick - inc) < acc) { jm = j; break; }
            }
            TransportMaterial mat = Grid.Materials[s.PairMaterial[jm]];
            if (compton)
            {
                c = mat.SampleCompton(e, ref rng, out double q);
                tally.Deposit(voxel, w * e * (1.0 - q)); // the Compton electron is absorbed locally
                e *= q;
            }
            else c = mat.SampleRayleigh(e, ref rng);
            u = MonteCarloScatter.Rotate(u, c, 2.0 * Math.PI * rng.Next());
            scattered = true;
            if (e < Options.CutoffKeV)
            {
                tally.Deposit(voxel, w * e);
                return;
            }
            if (compton) SetEnergy(s, e);
            if (w < Options.RouletteWeightFraction * w0)
            {
                if (rng.Next() < Options.RouletteSurvival) w /= Options.RouletteSurvival;
                else return;
            }
        }
    }

    private void SetEnergy(Scratch s, double e)
    {
        for (int m = 0; m < s.MassAtt.Length; m++)
        {
            s.MassAtt[m] = Grid.Materials[m].Total(e);
            s.MuPerDensity[m] = s.MassAtt[m] * TransportGrid.CmPerMm;
        }
    }

    /// <summary>Per-batch scratch buffers.</summary>
    private sealed class Scratch(int materials)
    {
        public readonly double[] MuPerDensity = new double[materials];
        public readonly double[] MassAtt = new double[materials];
        public readonly int[] PairMaterial = new int[TransportGrid.SlotsPerVoxel];
        public readonly double[] PairDensity = new double[TransportGrid.SlotsPerVoxel];
        public readonly double[] PairCoh = new double[TransportGrid.SlotsPerVoxel];
        public readonly double[] PairInc = new double[TransportGrid.SlotsPerVoxel];
    }

    /// <summary>A rotation by β about the z axis (the gantry turn of one history).</summary>
    private readonly struct Rotation(double beta)
    {
        private readonly double _c = Math.Cos(beta), _s = Math.Sin(beta);

        public Vec3 Apply(Vec3 v) => new(_c * v.X - _s * v.Y, _s * v.X + _c * v.Y, v.Z);

        public Vec3 Undo(Vec3 v) => new(_c * v.X + _s * v.Y, -_s * v.X + _c * v.Y, v.Z);

        public Vec3 UndoDirection(Vec3 v) => Undo(v);
    }
}
