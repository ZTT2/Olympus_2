namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// Runs the Monte Carlo batches of a CT scatter run's sparse views for the stopping rule of <see cref="CtScatterSimulation"/>: the CPU
/// (<see cref="CpuScatterBatchRunner"/>) or a GPU twin. A batch is identified by its view and number, which fix its Philox streams, so any
/// runner may compute batches ahead of the request (a GPU runs many at once) without changing what a batch draws.
/// </summary>
public interface IScatterBatchRunner
{
    /// <summary>
    /// Runs batches <paramref name="firstBatch"/> … <paramref name="firstBatch"/> + <paramref name="count"/> − 1 of sparse view
    /// <paramref name="view"/> and adds them, in batch order, to <paramref name="even"/> (even batch numbers) and <paramref name="odd"/>
    /// (odd ones): the two seed-halves of the stopping rule.
    /// </summary>
    void AddBatches(int view, int firstBatch, int count, ScatterTally even, ScatterTally odd, CancellationToken cancellationToken);

    /// <summary>
    /// How many views' stopping rules may run at once (each on its own thread, calling <see cref="AddBatches"/> concurrently): every core
    /// for the CPU runner (a round's few batches alone kept about 5 of 16 cores busy), and for a GPU runner, which serialises its device
    /// work and lets the views' smoothing and noise proxy run in parallel. A view's result depends only on its own batches, so the results
    /// are bit-identical however many run at once.
    /// </summary>
    int ConcurrentViews => 1;
}

/// <summary>Makes the batch runner of one CT scatter run from its sparse views' transports (index = view), its seed and its settings.</summary>
public delegate IScatterBatchRunner ScatterBatchRunnerFactory(IReadOnlyList<MonteCarloScatter> views, ulong seed, CtScatterOptions options);

/// <summary>
/// The CPU batch runner: each view's <see cref="MonteCarloScatter.RunBatches"/>, tallies added in batch order; the views run concurrently
/// (their batches inside each view run in parallel too), so a round's few batches no longer leave most cores idle.
/// </summary>
public sealed class CpuScatterBatchRunner(IReadOnlyList<MonteCarloScatter> views, ulong seed) : IScatterBatchRunner
{
    /// <inheritdoc />
    public int ConcurrentViews => Environment.ProcessorCount;

    /// <inheritdoc />
    public void AddBatches(int view, int firstBatch, int count, ScatterTally even, ScatterTally odd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(even);
        ArgumentNullException.ThrowIfNull(odd);
        ScatterTally[] tallies = views[view].RunBatches(seed, view, firstBatch, count, cancellationToken);
        for (int i = 0; i < tallies.Length; i++) ((firstBatch + i) % 2 == 0 ? even : odd).Add(tallies[i]);
    }
}
